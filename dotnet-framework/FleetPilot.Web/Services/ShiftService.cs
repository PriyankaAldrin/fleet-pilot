using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using System.IO;
using System.Linq;
using FleetPilot.Web.Api;
using FleetPilot.Web.Data;
using FleetPilot.Web.Platform;

namespace FleetPilot.Web.Services
{
    /// <summary>A shift is one in time and out time with the odometer at both ends.</summary>
    public class ShiftService
    {
        private readonly ClientContext _context;
        private readonly ClientDb _db;
        private readonly Caller _caller;

        public ShiftService(ClientContext context)
        {
            _context = context;
            _db = context.Db;
            _caller = context.Caller;
        }

        public ShiftDto Start(ShiftForm form)
        {
            // After being offline the app can send the same shift twice; return the one already saved.
            var existing = _db.ShiftsWithDetails.FirstOrDefault(s => s.ClientId == form.ClientId);
            if (existing != null)
            {
                if (existing.DriverId != _caller.Id) throw AppError.Conflict("This shift id is already in use.");
                return new ShiftDto(existing);
            }

            var driver = _db.Drivers.Include(d => d.User).FirstOrDefault(d => d.UserId == _caller.Id && !d.User.IsDeleted && d.User.IsActive);
            if (driver == null) throw AppError.Forbidden("Only active drivers can start shifts.");
            if (_db.Shifts.Any(s => s.DriverId == _caller.Id && s.Status == ShiftStatus.Active))
                throw AppError.Conflict("You already have an active shift. End it before starting a new one.");

            var vehicle = _db.Vehicles.FirstOrDefault(v => v.Id == form.VehicleId && !v.IsDeleted);
            if (vehicle == null) throw AppError.NotFound("Vehicle " + form.VehicleId + " was not found.");
            if (!vehicle.IsActive) throw AppError.Rule("This vehicle is not in service.");
            if (_db.Shifts.Any(s => s.VehicleId == vehicle.Id && s.Status == ShiftStatus.Active))
                throw AppError.Conflict("This vehicle is already in use by another driver.");

            var startTime = TimeOf(form);
            PhotoStore.Check(form.Photo);
            var shift = new Shift
            {
                ClientId = form.ClientId,
                DriverId = driver.UserId,
                Driver = driver,
                VehicleId = vehicle.Id,
                Vehicle = vehicle,
                StartTime = startTime,
                StartKm = form.Km,
                StartKmOcr = form.OcrKm,
                OcrConfidence = form.OcrConfidence,
                KmManuallyEdited = form.OcrKm != form.Km,
                StartPhotoUrl = PhotoStore.Save(form.Photo, _context.Client.Code, form.ClientId, "start"),
                StartLatitude = form.Latitude,
                StartLongitude = form.Longitude,
                RecordedOffline = form.RecordedOffline,
                Status = ShiftStatus.Active,
                Notes = form.Notes?.Trim(),
            };
            // A vehicle from the client's own table only has its first odometer from long ago, so a gap says nothing yet.
            var lastKm = vehicle.CurrentOdometer;
            if (vehicle.ExternalId != null && form.Km > lastKm && !_db.Shifts.Any(s => s.VehicleId == vehicle.Id)) lastKm = form.Km;
            AddFlags(shift, OdometerRules.CheckStart(form.Km, form.OcrKm, form.OcrConfidence, lastKm));
            _db.Shifts.Add(shift);
            try
            {
                using (var transaction = _db.Database.BeginTransaction())
                {
                    _db.SaveChanges(); // refuses a second active shift before the client's table is touched
                    shift.ExternalId = TimeRecords.Add(_context, shift);
                    if (shift.ExternalId != null) _db.SaveChanges();
                    transaction.Commit();
                }
            }
            catch (DbUpdateException ex) when (Sql.IsDuplicate(ex))
            {
                // Two starts at the same moment: the database allows one active shift per driver and per vehicle.
                throw AppError.Conflict("The driver or the vehicle already has an active shift.");
            }
            return new ShiftDto(shift);
        }

        public ShiftDto End(int id, ShiftForm form)
        {
            var shift = Load(id);
            if (!_caller.IsAdmin && shift.DriverId != _caller.Id) throw AppError.Forbidden("This is not your shift.");
            if (shift.Status == ShiftStatus.Completed)
            {
                if (shift.EndKm == form.Km) return new ShiftDto(shift); // sent twice after being offline
                throw AppError.Conflict("This shift has already ended.");
            }
            if (form.Km < shift.StartKm)
                throw AppError.Rule("End km (" + form.Km + ") cannot be lower than start km (" + shift.StartKm + ").");

            var endTime = TimeOf(form);
            if (endTime < shift.StartTime) endTime = shift.StartTime;

            // Admins may close a forgotten shift without a photo; drivers always need one.
            if (form.Photo != null || !_caller.IsAdmin)
            {
                PhotoStore.Check(form.Photo);
                shift.EndPhotoUrl = PhotoStore.Save(form.Photo, _context.Client.Code, shift.ClientId, "end");
            }

            var reasons = OdometerRules.CheckEnd(form.Km, form.OcrKm, form.OcrConfidence, shift.StartKm);
            if (_caller.IsAdmin) reasons.Add("Ended by admin " + _caller.Email + ".");

            shift.EndTime = endTime;
            shift.EndKm = form.Km;
            shift.EndKmOcr = form.OcrKm;
            shift.OcrConfidence = OdometerRules.Lowest(shift.OcrConfidence, form.OcrConfidence);
            shift.KmManuallyEdited |= form.OcrKm != form.Km;
            shift.EndLatitude = form.Latitude;
            shift.EndLongitude = form.Longitude;
            shift.RecordedOffline |= form.RecordedOffline;
            shift.Status = ShiftStatus.Completed;
            if (!string.IsNullOrWhiteSpace(form.Notes))
                shift.Notes = Cut(string.IsNullOrEmpty(shift.Notes) ? form.Notes.Trim() : shift.Notes + "\n" + form.Notes.Trim());
            AddFlags(shift, reasons);
            if (form.Km > shift.Vehicle.CurrentOdometer) shift.Vehicle.CurrentOdometer = form.Km;
            SaveWithTimeRecord(shift);
            return new ShiftDto(shift);
        }

        /// <summary>The signed-in driver's active shift, or null.</summary>
        public ShiftDto Active()
        {
            var shift = _db.ShiftsWithDetails.FirstOrDefault(s => s.DriverId == _caller.Id && s.Status == ShiftStatus.Active);
            return shift == null ? null : new ShiftDto(shift);
        }

        /// <summary>Admins see every shift; drivers see only their own.</summary>
        public Paged<ShiftDto> List(ShiftListQuery query)
        {
            var q = _db.ShiftsWithDetails.AsNoTracking();
            var driverId = _caller.IsAdmin ? query.DriverId : _caller.Id;
            if (driverId != null) q = q.Where(s => s.DriverId == driverId);
            if (query.VehicleId != null) q = q.Where(s => s.VehicleId == query.VehicleId);
            if (!string.IsNullOrEmpty(query.Status)) q = q.Where(s => s.Status == query.Status);
            if (query.Flagged != null) q = q.Where(s => s.IsFlagged == query.Flagged);
            if (query.NeedsReview == true) q = q.Where(s => s.IsFlagged && s.ReviewedAt == null);
            if (query.From != null)
            {
                var from = _context.Time.StartOfDayUtc(query.From.Value);
                q = q.Where(s => s.StartTime >= from);
            }
            if (query.To != null)
            {
                var to = _context.Time.StartOfDayUtc(query.To.Value.AddDays(1));
                q = q.Where(s => s.StartTime < to);
            }
            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var text = query.Search.Trim();
                q = q.Where(s => s.Driver.User.Name.Contains(text) || s.Vehicle.PlateNo.Contains(text));
            }
            return q.OrderByDescending(s => s.StartTime).ThenByDescending(s => s.Id).Page(query, s => new ShiftDto(s));
        }

        public ShiftDto Get(int id) => new ShiftDto(LoadVisible(id));

        public ShiftDto Review(int id, ReviewShiftRequest request)
        {
            var shift = Load(id);
            var startKm = request.StartKm ?? shift.StartKm;
            var endKm = request.EndKm ?? shift.EndKm;
            if (request.EndKm != null && shift.Status != ShiftStatus.Completed)
                throw AppError.Rule("End km can only be corrected after the shift has ended.");
            if (endKm < startKm) throw AppError.Rule("End km cannot be lower than start km.");

            shift.StartKm = startKm;
            if (endKm != null && endKm != shift.EndKm)
            {
                shift.EndKm = endKm;
                // Keep the vehicle's odometer in step when this is its most recent shift.
                if (!_db.Shifts.Any(s => s.VehicleId == shift.VehicleId && s.StartTime > shift.StartTime)) shift.Vehicle.CurrentOdometer = endKm.Value;
            }
            shift.ReviewedAt = DateTime.UtcNow;
            shift.ReviewedByUserId = _caller.Id;
            shift.ReviewNotes = request.ReviewNotes?.Trim();
            SaveWithTimeRecord(shift);
            return new ShiftDto(shift);
        }

        public Stream Photo(int id, string which, out string contentType)
        {
            var shift = LoadVisible(id);
            which = which.ToLowerInvariant();
            if (which != "start" && which != "end") throw AppError.Rule("Photo must be 'start' or 'end'.");
            var key = which == "start" ? shift.StartPhotoUrl : shift.EndPhotoUrl;
            if (key == null) throw AppError.NotFound("This shift has no such photo.");
            contentType = PhotoStore.TypeOf(key);
            return PhotoStore.Open(key) ?? throw AppError.NotFound("Photo file is missing.");
        }

        /// <summary>Both are saved, or neither.</summary>
        private void SaveWithTimeRecord(Shift shift)
        {
            using (var transaction = _db.Database.BeginTransaction())
            {
                _db.SaveChanges();
                TimeRecords.Update(_context, shift);
                transaction.Commit();
            }
        }

        private Shift Load(int id) => _db.ShiftsWithDetails.FirstOrDefault(s => s.Id == id) ?? throw Missing(id);

        private Shift LoadVisible(int id)
        {
            var shift = Load(id);
            if (!_caller.IsAdmin && shift.DriverId != _caller.Id) throw Missing(id);
            return shift;
        }

        private static AppError Missing(int id) => AppError.NotFound("Shift " + id + " was not found.");

        private static DateTime TimeOf(ShiftForm form)
        {
            var now = DateTime.UtcNow;
            if (!form.RecordedOffline || form.CapturedAt == null) return now; // online: the server's clock counts
            if (form.CapturedAt > now.AddMinutes(5))
                throw AppError.Rule("The device clock is ahead of the server. Check the phone's date and time.");
            if (form.CapturedAt < now.AddHours(-OdometerRules.MaxOfflineHours))
                throw AppError.Rule("Offline records older than " + OdometerRules.MaxOfflineHours + " hours cannot be synced. Contact your administrator.");
            return form.CapturedAt.Value;
        }

        private static void AddFlags(Shift shift, IEnumerable<string> reasons)
        {
            var all = ShiftDto.SplitReasons(shift.FlagReasons).Concat(reasons.Select(r => r.Replace(';', ','))).Distinct().ToList();
            if (all.Count == 0) return;
            shift.IsFlagged = true;
            shift.FlagReasons = Cut(string.Join("; ", all));
            shift.ReviewedAt = null; // new issues need a fresh look
        }

        private static string Cut(string s) => s.Length <= 1000 ? s : s.Substring(0, 999) + "…";
    }
}

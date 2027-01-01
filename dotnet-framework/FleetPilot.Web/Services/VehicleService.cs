using System;
using System.Collections.Generic;
using System.Linq;
using FleetPilot.Web.Api;
using FleetPilot.Web.Data;
using FleetPilot.Web.Platform;

namespace FleetPilot.Web.Services
{
    public class VehicleService
    {
        private readonly ClientDb _db;
        private readonly ClientContext _context;

        public VehicleService(ClientContext context)
        {
            _context = context;
            _db = context.Db;
        }

        private IQueryable<Vehicle> Vehicles => _db.Vehicles.Where(v => !v.IsDeleted);

        public Paged<VehicleDto> List(UserListQuery query)
        {
            DispatchSync.TryRun(_context);
            var q = Vehicles;
            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var s = query.Search.Trim();
                q = q.Where(v => v.PlateNo.Contains(s) || v.Make.Contains(s) || v.Model.Contains(s) || v.Color.Contains(s));
            }
            if (query.IsActive != null) q = q.Where(v => v.IsActive == query.IsActive);
            var inUse = new HashSet<int>(_db.Shifts.Where(s => s.Status == ShiftStatus.Active).Select(s => s.VehicleId));
            return q.OrderBy(v => v.PlateNo).ThenBy(v => v.Id).Page(query, v => new VehicleDto(v, inUse.Contains(v.Id)));
        }

        /// <summary>What a driver can choose from: in service and not in an active shift.</summary>
        public List<VehicleDto> Available()
        {
            DispatchSync.TryRun(_context);
            return Vehicles.Where(v => v.IsActive && !_db.Shifts.Any(s => s.VehicleId == v.Id && s.Status == ShiftStatus.Active))
                .OrderBy(v => v.PlateNo).ToList().Select(v => new VehicleDto(v, false)).ToList();
        }

        public bool FromDispatch(int id) => _db.Vehicles.Any(v => v.Id == id && v.ExternalId != null);

        public VehicleDto Get(int id) => new VehicleDto(Load(id), InUse(id));

        public VehicleDto Add(VehicleRequest request)
        {
            if (_context.Tables != null) throw AppError.Rule("Add the vehicle in the dispatch system. It then appears here.");
            var vehicle = new Vehicle();
            Fill(vehicle, request);
            _db.Vehicles.Add(vehicle);
            _db.SaveChanges();
            return new VehicleDto(vehicle, false);
        }

        public VehicleDto Change(int id, VehicleRequest request)
        {
            var vehicle = Load(id);
            var inUse = InUse(id);
            if (inUse && !request.IsActive) throw AppError.Rule("This vehicle is in an active shift. End the shift before deactivating it.");
            if (vehicle.ExternalId == null) Fill(vehicle, request);
            else
            {
                // The rest comes from the dispatch system and would be replaced again.
                vehicle.Color = request.Color?.Trim();
                vehicle.CurrentOdometer = request.CurrentOdometer;
                vehicle.IsActive = request.IsActive;
            }
            _db.SaveChanges();
            return new VehicleDto(vehicle, inUse);
        }

        public void Delete(int id)
        {
            var vehicle = Load(id);
            if (vehicle.ExternalId != null) throw AppError.Rule("This vehicle comes from the dispatch system. Turn off Active instead.");
            if (InUse(id)) throw AppError.Rule("This vehicle is in an active shift. End the shift before deleting it.");
            vehicle.IsDeleted = true; // kept for the reports
            vehicle.DeletedAt = DateTime.UtcNow;
            _db.SaveChanges();
        }

        private void Fill(Vehicle v, VehicleRequest request)
        {
            var plate = request.PlateNo.Trim().ToUpperInvariant();
            if (Vehicles.Any(x => x.PlateNo == plate && x.Id != v.Id)) throw AppError.Conflict("A vehicle with plate " + plate + " already exists.");
            v.PlateNo = plate;
            v.Make = request.Make.Trim();
            v.Model = request.Model.Trim();
            v.Year = request.Year;
            v.Color = request.Color?.Trim();
            v.CurrentOdometer = request.CurrentOdometer;
            v.IsActive = request.IsActive;
        }

        private bool InUse(int id) => _db.Shifts.Any(s => s.VehicleId == id && s.Status == ShiftStatus.Active);

        private Vehicle Load(int id) =>
            Vehicles.FirstOrDefault(v => v.Id == id) ?? throw AppError.NotFound("Vehicle " + id + " was not found.");
    }
}

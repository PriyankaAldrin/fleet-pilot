using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Linq.Expressions;
using FleetPilot.Web.Api;
using FleetPilot.Web.Data;
using FleetPilot.Web.Platform;

namespace FleetPilot.Web.Services
{
    /// <summary>
    /// A shift belongs to the day it started, in the client's time zone. Hours and km only count finished shifts;
    /// active shifts are listed but add nothing yet.
    /// </summary>
    public class ReportService
    {
        private readonly ClientContext _context;
        private readonly ClientDb _db;

        public ReportService(ClientContext context)
        {
            _context = context;
            _db = context.Db;
        }

        public DashboardDto Dashboard()
        {
            var from = _context.Time.StartOfDayUtc(_context.Time.Today);
            var to = _context.Time.StartOfDayUtc(_context.Time.Today.AddDays(1));
            var details = _db.ShiftsWithDetails.AsNoTracking();
            var active = details.Where(s => s.Status == ShiftStatus.Active).OrderBy(s => s.StartTime).ToList();
            var today = _db.Shifts.Where(s => s.StartTime >= from && s.StartTime < to);
            var flagged = details.Where(s => s.IsFlagged && s.ReviewedAt == null);
            return new DashboardDto
            {
                ActiveShifts = active.Count,
                ShiftsToday = today.Count(),
                KmToday = today.Where(s => s.EndKm != null).Sum(s => s.EndKm - s.StartKm) ?? 0,
                FlaggedAwaitingReview = flagged.Count(),
                ActiveDrivers = _db.Drivers.Count(d => !d.User.IsDeleted && d.User.IsActive),
                ActiveVehicles = _db.Vehicles.Count(v => !v.IsDeleted && v.IsActive),
                ActiveShiftList = active.Select(s => new ShiftDto(s)).ToList(),
                RecentFlagged = flagged.OrderByDescending(s => s.StartTime).Take(10).ToList().Select(s => new ShiftDto(s)).ToList(),
            };
        }

        public Paged<AuditLog> Changes(AuditLogQuery query)
        {
            IQueryable<AuditLog> q = _db.AuditLogs.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(query.EntityType)) q = q.Where(l => l.EntityType == query.EntityType);
            if (!string.IsNullOrWhiteSpace(query.EntityId)) q = q.Where(l => l.EntityId == query.EntityId);
            if (!string.IsNullOrWhiteSpace(query.Search)) q = q.Where(l => l.UserEmail.Contains(query.Search));
            return q.OrderByDescending(l => l.Id).Page(query, l => l);
        }

        public EntityReport Driver(int id, ReportQuery query)
        {
            // Deleted drivers and vehicles stay in the reports.
            var driver = _db.Drivers.Include(d => d.User).FirstOrDefault(d => d.UserId == id)
                ?? throw AppError.NotFound("Driver " + id + " was not found.");
            return Entity("Driver", id, driver.User.Name,
                (driver.LicenseNo.Length == 0 ? "Driver " + driver.DispatchCode : "Licence " + driver.LicenseNo) + (string.IsNullOrEmpty(driver.User.Phone) ? "" : " · " + driver.User.Phone),
                query, s => s.DriverId == id, s => s.Vehicle.PlateNo + " (" + s.Vehicle.Make + " " + s.Vehicle.Model + ")");
        }

        public EntityReport Vehicle(int id, ReportQuery query)
        {
            var v = _db.Vehicles.FirstOrDefault(x => x.Id == id) ?? throw AppError.NotFound("Vehicle " + id + " was not found.");
            return Entity("Vehicle", id, v.PlateNo,
                (v.Year == 0 ? "" : v.Year + " ") + v.Make + " " + v.Model + (string.IsNullOrEmpty(v.Color) ? "" : " · " + v.Color) + " · odometer " + v.CurrentOdometer.ToString("N0") + " km",
                query, s => s.VehicleId == id, s => s.Driver.User.Name);
        }

        public SummaryReport Drivers(ReportQuery query)
        {
            var shifts = Load(query, s => true);
            // Deleted drivers are only listed when they drove in the period.
            var drivers = _db.Drivers.Include(d => d.User).AsNoTracking().Where(d => !d.User.IsDeleted).ToList()
                .Concat(shifts.Select(s => s.Driver).Where(d => d.User.IsDeleted).GroupBy(d => d.UserId).Select(g => g.First()));
            return Summary("Drivers", query, drivers.Select(d => new SummaryRow
            {
                Id = d.UserId, Name = d.User.Name, Detail = d.LicenseNo, Totals = Totals(shifts.Where(s => s.DriverId == d.UserId).ToList()),
            }));
        }

        public SummaryReport Vehicles(ReportQuery query)
        {
            var shifts = Load(query, s => true);
            var vehicles = _db.Vehicles.AsNoTracking().Where(v => !v.IsDeleted).ToList()
                .Concat(shifts.Select(s => s.Vehicle).Where(v => v.IsDeleted).GroupBy(v => v.Id).Select(g => g.First()));
            return Summary("Vehicles", query, vehicles.Select(v => new SummaryRow
            {
                Id = v.Id, Name = v.PlateNo, Detail = v.Make + " " + v.Model, Totals = Totals(shifts.Where(s => s.VehicleId == v.Id).ToList()),
            }));
        }

        private EntityReport Entity(string kind, int id, string title, string subtitle, ReportQuery query,
            Expression<Func<Shift, bool>> filter, Func<Shift, string> counterpart)
        {
            var shifts = Load(query, filter);
            var report = new EntityReport
            {
                Kind = kind, Id = id, Title = title, Subtitle = subtitle, Totals = Totals(shifts),
                Shifts = shifts.Select(s => new ReportShiftLine
                {
                    ShiftId = s.Id,
                    StartLocal = _context.Time.ToLocal(s.StartTime),
                    EndLocal = s.EndTime == null ? (DateTime?)null : _context.Time.ToLocal(s.EndTime.Value),
                    Counterpart = counterpart(s),
                    StartKm = s.StartKm,
                    EndKm = s.EndKm,
                    DistanceKm = Distance(s),
                    Hours = Math.Round(Hours(s), 2),
                    IsFlagged = s.IsFlagged,
                }).ToList(),
            };
            return Period(report, query);
        }

        private SummaryReport Summary(string kind, ReportQuery query, IEnumerable<SummaryRow> rows) => Period(new SummaryReport
        {
            Kind = kind, Rows = rows.OrderByDescending(r => r.Totals.TotalKm).ThenBy(r => r.Name).ToList(),
        }, query);

        private T Period<T>(T report, ReportQuery query) where T : Report
        {
            report.From = Dates.Text(query.From);
            report.To = Dates.Text(query.To);
            report.TimeZone = _context.Time.Id;
            return report;
        }

        private List<Shift> Load(ReportQuery query, Expression<Func<Shift, bool>> filter)
        {
            var checks = new Checks();
            if (query.From == null) checks.Fail("from", "From is required.");
            if (query.To == null) checks.Fail("to", "To is required.");
            if (query.To < query.From) checks.Fail("to", "'To' must be on or after 'From'.");
            checks.Done();
            if ((query.To.Value.Date - query.From.Value.Date).TotalDays > 366) throw AppError.Rule("Reports can cover at most one year.");
            var from = _context.Time.StartOfDayUtc(query.From.Value);
            var to = _context.Time.StartOfDayUtc(query.To.Value.AddDays(1));
            return _db.ShiftsWithDetails.AsNoTracking().Where(s => s.StartTime >= from && s.StartTime < to).Where(filter)
                .OrderBy(s => s.StartTime).ToList();
        }

        private static ReportTotals Totals(List<Shift> shifts)
        {
            var done = shifts.Where(s => s.Status == ShiftStatus.Completed).ToList();
            var hours = done.Sum(s => Hours(s));
            var km = done.Sum(s => Distance(s));
            return new ReportTotals
            {
                Shifts = shifts.Count,
                CompletedShifts = done.Count,
                TotalHours = Math.Round(hours, 2),
                TotalKm = km,
                AverageHoursPerShift = done.Count == 0 ? 0 : Math.Round(hours / done.Count, 2),
                AverageKmPerShift = done.Count == 0 ? 0 : Math.Round((double)km / done.Count, 1),
                // Very short shifts (tests, mistakes) would give absurd speeds, so they count as zero.
                AverageKmPerHour = hours < 0.1 ? 0 : Math.Round(km / hours, 1),
                FlaggedShifts = shifts.Count(s => s.IsFlagged),
            };
        }

        private static int Distance(Shift s) => s.EndKm == null ? 0 : s.EndKm.Value - s.StartKm;

        private static double Hours(Shift s) => s.EndTime == null ? 0 : (s.EndTime.Value - s.StartTime).TotalHours;
    }
}

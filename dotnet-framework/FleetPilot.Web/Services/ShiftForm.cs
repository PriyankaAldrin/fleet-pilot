using System;
using System.Collections.Specialized;
using System.Globalization;
using System.Web;
using FleetPilot.Web.Api;

namespace FleetPilot.Web.Services
{
    /// <summary>The form with the odometer photo that the app posts at sign in (start) and sign out (end).</summary>
    public class ShiftForm
    {
        public Guid ClientId { get; private set; }
        public int VehicleId { get; private set; }
        /// <summary>The odometer value the driver confirmed.</summary>
        public int Km { get; private set; }
        /// <summary>The value the phone read from the photo, if any.</summary>
        public int? OcrKm { get; private set; }
        public double? OcrConfidence { get; private set; }
        public double? Latitude { get; private set; }
        public double? Longitude { get; private set; }
        /// <summary>The phone's time of the photo. Only used when the shift was recorded offline.</summary>
        public DateTime? CapturedAt { get; private set; }
        public bool RecordedOffline { get; private set; }
        public string Notes { get; private set; }
        public HttpPostedFile Photo { get; private set; }

        public static ShiftForm Read(HttpRequest request, bool start)
        {
            var values = request.Form;
            var checks = new Checks();
            var form = new ShiftForm
            {
                OcrKm = Int(values, "ocrKm", checks),
                OcrConfidence = Number(values, "ocrConfidence", checks),
                Latitude = Number(values, "latitude", checks),
                Longitude = Number(values, "longitude", checks),
                RecordedOffline = string.Equals(values["recordedOffline"], "true", StringComparison.OrdinalIgnoreCase),
                Notes = values["notes"],
                Photo = request.Files["photo"],
            };

            var kmField = start ? "startKm" : "endKm";
            var km = Int(values, kmField, checks);
            if (string.IsNullOrEmpty(values[kmField])) checks.Required(kmField, null);
            form.Km = km ?? 0;

            if (start)
            {
                if (Guid.TryParse(values["clientId"], out var id) && id != Guid.Empty) form.ClientId = id;
                else checks.Fail("clientId", "Client id is required.");
                form.VehicleId = Int(values, "vehicleId", checks) ?? 0;
                if (form.VehicleId <= 0) checks.Fail("vehicleId", "Choose a vehicle.");
                if (form.Photo == null) checks.Fail("photo", "An odometer photo is required.");
            }

            var captured = values["capturedAt"];
            if (!string.IsNullOrEmpty(captured))
            {
                // Without an offset it is UTC.
                if (DateTime.TryParse(captured, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time))
                    form.CapturedAt = time;
                else checks.Fail("capturedAt", "This value could not be read.");
            }

            checks.Range(kmField, km, 0, Checks.MaxOdometer)
                .Range("ocrKm", form.OcrKm, 0, Checks.MaxOdometer)
                .Range("ocrConfidence", form.OcrConfidence, 0, 1)
                .Range("latitude", form.Latitude, -90, 90)
                .Range("longitude", form.Longitude, -180, 180)
                .Max("notes", form.Notes, 500)
                .Done();
            return form;
        }

        private static int? Int(NameValueCollection values, string field, Checks checks)
        {
            var text = values[field];
            if (string.IsNullOrEmpty(text)) return null;
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) return n;
            checks.Fail(field, "This value could not be read.");
            return null;
        }

        private static double? Number(NameValueCollection values, string field, Checks checks)
        {
            var text = values[field];
            if (string.IsNullOrEmpty(text)) return null;
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return n;
            checks.Fail(field, "This value could not be read.");
            return null;
        }
    }
}

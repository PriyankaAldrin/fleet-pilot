using System;
using System.Collections.Generic;
using System.Linq;

namespace FleetPilot.Web.Services
{
    /// <summary>Decides whether an admin should look at an odometer reading.</summary>
    public static class OdometerRules
    {
        public const double MinConfidence = 0.80;
        public const int MaxKmPerShift = 1000;
        public const int MaxGapBetweenShiftsKm = 50;
        public const int MaxOfflineHours = 72;

        public static List<string> CheckStart(int km, int? readByPhone, double? confidence, int vehicleLastKm)
        {
            var reasons = CheckReading("Start", km, readByPhone, confidence);
            if (km < vehicleLastKm)
                reasons.Add("Start reading " + km + " km is below the vehicle's last odometer " + vehicleLastKm + " km.");
            else if (km - vehicleLastKm > MaxGapBetweenShiftsKm)
                reasons.Add("Start reading is " + (km - vehicleLastKm) + " km above the vehicle's last odometer; driving may be unlogged.");
            return reasons;
        }

        public static List<string> CheckEnd(int km, int? readByPhone, double? confidence, int startKm)
        {
            var reasons = CheckReading("End", km, readByPhone, confidence);
            if (km - startKm > MaxKmPerShift)
                reasons.Add("Shift distance " + (km - startKm) + " km is above the " + MaxKmPerShift + " km limit.");
            return reasons;
        }

        private static List<string> CheckReading(string label, int km, int? readByPhone, double? confidence)
        {
            var reasons = new List<string>();
            if (readByPhone == null)
                reasons.Add(label + ": no reading was detected on the photo; value was typed by the driver.");
            else if (readByPhone != km)
                reasons.Add(label + ": driver changed the reading from " + readByPhone + " to " + km + " km.");
            if (confidence < MinConfidence)
                reasons.Add(label + ": low confidence on the device reading (" + Math.Round(confidence.Value * 100) + "%).");
            return reasons;
        }

        public static double? Lowest(params double?[] values) => values.Min();
    }
}

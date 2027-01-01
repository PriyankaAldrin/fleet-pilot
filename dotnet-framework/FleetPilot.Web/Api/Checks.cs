using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using FleetPilot.Web.Platform;

namespace FleetPilot.Web.Api
{
    /// <summary>One or more fields are wrong. The app shows each message next to its field.</summary>
    public class FieldErrors : AppError
    {
        public FieldErrors(Dictionary<string, string[]> errors) : base(400, "One or more fields are invalid.") { Errors = errors; }

        public Dictionary<string, string[]> Errors { get; }
    }

    /// <summary>Collects what is wrong with a request. End with Done().</summary>
    public class Checks
    {
        public const int MaxOdometer = 9999999;
        private readonly Dictionary<string, List<string>> _errors = new Dictionary<string, List<string>>();

        public Checks Fail(string field, string message)
        {
            if (!_errors.TryGetValue(field, out var list)) _errors[field] = list = new List<string>();
            list.Add(message);
            return this;
        }

        public Checks Required(string field, string value, int max = 0)
        {
            if (string.IsNullOrWhiteSpace(value)) return Fail(field, Label(field) + " is required.");
            return Max(field, value, max);
        }

        public Checks Max(string field, string value, int max)
        {
            if (max > 0 && value != null && value.Length > max) Fail(field, Label(field) + " can have up to " + max + " characters.");
            return this;
        }

        public Checks Email(string field, string value)
        {
            Required(field, value, 256);
            if (!string.IsNullOrWhiteSpace(value) && !Regex.IsMatch(value.Trim(), @"^[^@\s]+@[^@\s]+$")) Fail(field, "Enter a valid email address.");
            return this;
        }

        public Checks Phone(string field, string value)
        {
            Max(field, value, 30);
            if (value != null && !Regex.IsMatch(value, @"^[+0-9 ()\-]*$")) Fail(field, "Phone may only contain digits, spaces, +, - and brackets.");
            return this;
        }

        public Checks Password(string field, string value)
        {
            try { Passwords.EnsureStrong(value); }
            catch (AppError ex) { Fail(field, ex.Message); }
            return this;
        }

        public Checks Range(string field, double? value, double min, double max)
        {
            if (value < min || value > max) Fail(field, Label(field) + " must be between " + min.ToString("0", CultureInfo.InvariantCulture) + " and " + max.ToString("0", CultureInfo.InvariantCulture) + ".");
            return this;
        }

        public Checks OneOf(string field, string value, string[] allowed)
        {
            if (!string.IsNullOrEmpty(value) && !allowed.Contains(value, StringComparer.OrdinalIgnoreCase))
                Fail(field, Label(field) + " must be one of: " + string.Join(", ", allowed) + ".");
            return this;
        }

        public void Done()
        {
            if (_errors.Count > 0) throw new FieldErrors(_errors.ToDictionary(e => e.Key, e => e.Value.ToArray()));
        }

        /// <summary>"pickupLocation" becomes "Pickup location".</summary>
        private static string Label(string field)
        {
            var words = Regex.Replace(field, "([A-Z])", " $1").ToLowerInvariant();
            return char.ToUpperInvariant(words[0]) + words.Substring(1);
        }
    }
}

using System;
using System.IO;
using System.Web;
using FleetPilot.Web.Platform;

namespace FleetPilot.Web.Services
{
    /// <summary>Odometer photos on the server's disk. The path below PhotosFolder is kept on the shift.</summary>
    public static class PhotoStore
    {
        private const int MaxBytes = 8 * 1024 * 1024;

        public static void Check(HttpPostedFile photo)
        {
            if (photo == null || photo.ContentLength == 0) throw AppError.Rule("An odometer photo is required.");
            if (photo.ContentLength > MaxBytes) throw AppError.Rule("Photo is larger than 8 MB.");
            var type = (photo.ContentType ?? "").ToLowerInvariant();
            if (type != "image/jpeg" && type != "image/jpg" && type != "image/png") throw AppError.Rule("Photo must be a JPEG or PNG image.");
        }

        public static string Save(HttpPostedFile photo, string clientCode, Guid shift, string which)
        {
            var extension = photo.ContentType.ToLowerInvariant().Contains("png") ? "png" : "jpg";
            var key = DateTime.UtcNow.ToString("yyyy'/'MM") + "/" + clientCode + "/" + shift.ToString("N") + "-" + which + "." + extension;
            var file = FullPath(key);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            photo.SaveAs(file);
            return key;
        }

        /// <summary>Null when the file is missing.</summary>
        public static Stream Open(string key)
        {
            var file = FullPath(key);
            return File.Exists(file) ? File.OpenRead(file) : null;
        }

        public static string TypeOf(string key) => key.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg";

        private static string FullPath(string key)
        {
            var root = Path.GetFullPath(Settings.PhotosFolder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var file = Path.GetFullPath(Path.Combine(root, key));
            if (!file.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Invalid photo path.");
            return file;
        }
    }
}

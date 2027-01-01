using System;
using System.Configuration;
using System.Web;

namespace FleetPilot.Web.Platform
{
    /// <summary>Values from Web.config.</summary>
    public static class Settings
    {
        public static string MasterConnection
        {
            get
            {
                var c = ConfigurationManager.ConnectionStrings["Master"];
                return c == null ? "" : c.ConnectionString;
            }
        }

        public static string EncryptionKey => Get("EncryptionKey");
        public static string JwtSigningKey => Get("JwtSigningKey");
        public static string PanelAdminEmail => Get("PanelAdminEmail");
        public static string PanelAdminPassword => Get("PanelAdminPassword");
        public static int LoginsPerMinute => int.TryParse(Get("LoginsPerMinute"), out var n) ? n : 10;

        public static string PhotosFolder
        {
            get
            {
                var folder = Get("PhotosFolder");
                if (folder.Length == 0) folder = "~/App_Data/Photos";
                return folder.StartsWith("~/", StringComparison.Ordinal)
                    ? System.IO.Path.Combine(HttpRuntime.AppDomainAppPath, folder.Substring(2).Replace('/', System.IO.Path.DirectorySeparatorChar))
                    : folder;
            }
        }

        /// <summary>Why this request may not be served with the current settings, or null when all is well.</summary>
        public static string Problem(HttpRequestBase request)
        {
            if (MasterConnection.Length == 0 || MasterConnection.Contains("YOUR_SQL_SERVER"))
                return "The connection string in Web.config has not been filled in yet.";
            if (EncryptionKey.Length < 32 || JwtSigningKey.Length < 32)
                return "EncryptionKey and JwtSigningKey in Web.config must each have at least 32 characters.";
            // The sample keys are public, so they are only good for trying the site on its own computer.
            if (!request.IsLocal && (EncryptionKey.StartsWith("dev-only", StringComparison.Ordinal) || JwtSigningKey.StartsWith("dev-only", StringComparison.Ordinal)))
                return "EncryptionKey and JwtSigningKey in Web.config are still the sample values.";
            return null;
        }

        private static string Get(string key) => ConfigurationManager.AppSettings[key] ?? "";
    }
}

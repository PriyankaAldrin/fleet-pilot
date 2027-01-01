using System;

namespace FleetPilot.Web.Platform
{
    /// <summary>A problem the user can fix. The message is shown to them; Status is the API's HTTP status.</summary>
    public class AppError : Exception
    {
        public AppError(int status, string message) : base(message) { Status = status; }

        public int Status { get; }

        public static AppError Unauthorized(string m) => new AppError(401, m);
        public static AppError Forbidden(string m) => new AppError(403, m);
        public static AppError NotFound(string m) => new AppError(404, m);
        public static AppError Conflict(string m) => new AppError(409, m);
        public static AppError Rule(string m) => new AppError(422, m);
    }
}

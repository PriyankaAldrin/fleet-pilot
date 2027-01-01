using System.Net;
using System.Text.Encodings.Web;
using FleetPilot.Api.Data;
using Microsoft.Data.SqlClient;

namespace FleetPilot.Api.Platform;

/// <summary>
/// Prepares the master database. When it cannot be reached the site still starts, explains the problem
/// in the browser, and tries again on a later request, so fixing SQL Server needs no restart.
/// </summary>
public sealed class MasterDatabase(IServiceProvider services, IConfiguration config, ILogger<MasterDatabase> logger)
{
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(5);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTime _lastTry;
    private volatile bool _ready;
    private string _error = "";

    /// <summary>Null when the database is ready, otherwise why it is not.</summary>
    public async Task<string?> PrepareAsync()
    {
        if (_ready) return null;
        await _gate.WaitAsync();
        try
        {
            if (_ready) return null;
            if (DateTime.UtcNow - _lastTry < RetryAfter) return _error;
            try
            {
                if ((config.GetConnectionString("Master") ?? "").Contains("YOUR_SQL_SERVER"))
                    throw new InvalidOperationException("The connection string has not been filled in yet.");
                await DbInitializer.InitializeAsync(services, config.GetValue("Database:MigrateOnStartup", true));
                _ready = true;
                return null;
            }
            catch (Exception ex)
            {
                logger.LogCritical(ex, "Could not open the master database. Check ConnectionStrings:Master.");
                _error = ex is SqlException or InvalidOperationException or ArgumentException ? ex.Message : "Unexpected error. See the log.";
                return _error;
            }
            finally
            {
                _lastTry = DateTime.UtcNow;
            }
        }
        finally
        {
            _gate.Release();
        }
    }
}

/// <summary>Answers every request with the reason while the master database is not available.</summary>
public sealed class MasterDatabaseMiddleware(RequestDelegate next, MasterDatabase master, IHostEnvironment env)
{
    public async Task InvokeAsync(HttpContext http)
    {
        if (await master.PrepareAsync() is not { } error)
        {
            await next(http);
            return;
        }

        http.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        http.Response.Headers.CacheControl = "no-store";
        if (http.Request.Path.StartsWithSegments("/api") || http.Request.Path.StartsWithSegments("/health"))
        {
            await http.Response.WriteAsJsonAsync(new { title = "Service unavailable", detail = "The server cannot reach its database.", status = 503 });
            return;
        }

        // The details name the server, so only someone on this computer sees them.
        var local = env.IsDevelopment() || (http.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip));
        var file = env.IsDevelopment() ? "appsettings.json" : "appsettings.Production.json";
        var details = local
            ? $"""
               <p>SQL Server said:</p><pre>{HtmlEncoder.Default.Encode(error)}</pre>
               <p>Check these, then refresh this page:</p>
               <ol>
                 <li>In <code>{file}</code>, <code>ConnectionStrings</code> &rarr; <code>Master</code> has the same server
                     name, user and password that work in SQL Server Management Studio.</li>
                 <li>A backslash in the server name is written twice, for example <code>PC\\SQLEXPRESS</code>.</li>
                 <li>SQL Server is running, and its firewall allows this computer.</li>
               </ol>
               <p>After changing <code>{file}</code>, stop the site and run it again.</p>
               """
            : "<p>Please try again in a few minutes. The reason is in the server's log.</p>";
        http.Response.ContentType = "text/html; charset=utf-8";
        await http.Response.WriteAsync($$"""
            <!DOCTYPE html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
            <title>Database not connected - Fleet Pilot</title>
            <style>body{font:16px/1.5 system-ui,"Segoe UI",sans-serif;color:#1b2430;background:#f4f6f9;margin:0}
            main{max-width:720px;margin:48px auto;padding:24px;background:#fff;border:1px solid #d9dfe7;border-radius:8px}
            h1{font-size:24px;margin-top:0}pre{white-space:pre-wrap;background:#fde8e8;color:#8a1c1c;padding:12px;border-radius:6px}
            code{background:#eef1f5;padding:2px 6px;border-radius:4px}</style></head>
            <body><main><h1>The panel can't connect to its database</h1>{{details}}</main></body></html>
            """);
    }
}

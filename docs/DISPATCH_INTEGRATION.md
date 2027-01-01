# Connect a dispatch system

The dispatch system calls this API over https when a booking is given to a driver. The driver sees it
in the app, accepts it and finishes it, and the dispatch system can read the status back.

## Before you start

1. In `/panel`, add the client, set up its tables and press **Create new key**. Each client has its own
   key, and the key decides whose database a booking goes into.
2. In the app, sign in as that client's admin and set each driver's **Dispatch code** to the driver's id
   in the dispatch system. If you skip this, send the driver's sign in email instead.

Send the key with every call, in the `X-Api-Key` header. Keep it on the server, never in a web page.

## Calls

| Call | What it does |
| --- | --- |
| `POST /api/v1/dispatch/bookings` | Sends a booking. Sending the same `reference` again updates it. |
| `POST /api/v1/dispatch/bookings/cancel` with `{"reference":"BK1001"}` | Cancels it. |
| `GET /api/v1/dispatch/bookings?reference=BK1001` | One booking's status. |
| `GET /api/v1/dispatch/bookings?changedSince=2027-01-01T08:00:00Z` | Everything changed since then, oldest first, in pages (`page`, `pageSize` up to 100). |

| Field | |
| --- | --- |
| `reference` | Required. Your booking number, up to 50 characters. |
| `driverCode` or `driverEmail` | One is required. |
| `pickupTime` | Required. Without an offset it is the client's local time; `2027-01-02T09:00:00Z` is UTC. |
| `pickupLocation` | Required. |
| `dropoffLocation`, `passengerName`, `passengerPhone`, `passengers`, `notes` | Optional. |

- Status goes `Assigned`, `Accepted`, `Completed`, or `Cancelled`. Times in answers are UTC.
- Giving a booking to another driver, or sending a cancelled one again, sets it back to `Assigned`.
- Other changes keep the driver's acceptance.
- A finished booking cannot be changed (409).
- `400` or `422` means the data has to be fixed; the `detail` field says what. `401` means the key is
  wrong or the client is turned off. On a timeout or a `5xx`, send it again: nothing is duplicated.

## C# example

Works in .NET Framework 4.6.1 or later and in newer .NET. It needs the `Newtonsoft.Json` package and, in .NET Framework,
a reference to `System.Net.Http`.

```csharp
using System;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;

public sealed class FleetPilotClient
{
    private readonly HttpClient _http;

    public FleetPilotClient(string baseUrl, string apiKey)
    {
        _http = new HttpClient { BaseAddress = new Uri(baseUrl) };
        _http.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
    }

    public Task SendBookingAsync(string reference, string driverCode, DateTime pickupTime, string pickup, string dropoff)
    {
        return PostAsync("/api/v1/dispatch/bookings", new
        {
            reference,
            driverCode,
            pickupTime,
            pickupLocation = pickup,
            dropoffLocation = dropoff,
        });
    }

    public Task CancelBookingAsync(string reference)
    {
        return PostAsync("/api/v1/dispatch/bookings/cancel", new { reference });
    }

    private async Task PostAsync(string path, object body)
    {
        var json = new StringContent(JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json");
        var response = await _http.PostAsync(path, json).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException("Fleet Pilot answered " + (int)response.StatusCode + ": " +
                await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }
}
```

Keep one `FleetPilotClient` for the life of the application, and call it where a booking is assigned:

```csharp
await fleetPilot.SendBookingAsync("BK1001", "D-7", pickupTime, "DXB Terminal 3", "Downtown");
```

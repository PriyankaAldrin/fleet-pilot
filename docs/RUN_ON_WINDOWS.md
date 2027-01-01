# Run the client panel on Windows, without a command window

Use **A** to put it on IIS, which is how it runs for real. Use **B** to run it from Visual Studio while
you work on the code.

Both need a SQL Server you can reach. In SQL Server Management Studio, right-click **Databases** →
**New Database** and create an empty one named `FleetPilotMaster`. This is the panel's own database;
its tables are created on the first start.

---

## A. IIS, with the ready-made zip

### 1. Once per server

1. Install the **ASP.NET Core 8 Hosting Bundle**:
   https://dotnet.microsoft.com/download/dotnet/8.0 → *ASP.NET Core Runtime* → Windows → **Hosting Bundle**.
   IIS has to be installed first (Windows search → *Turn Windows features on or off* → Internet
   Information Services).
2. Restart the computer, or in **IIS Manager** click the server name and then **Restart**.

### 2. Copy the files

1. Right-click `fleet-pilot-iis.zip` → **Extract All**, into `C:\inetpub\fleetpilot`.
   `web.config` and `FleetPilot.Api.dll` must be directly in that folder.
2. In File Explorer, create the folder `C:\FleetPilotData`. Photos and logs go there.

### 3. Fill in the settings

Open `C:\inetpub\fleetpilot\appsettings.Production.json` in Notepad (run Notepad as administrator if it
will not save) and change:

| Setting | Put |
| --- | --- |
| `Master` under `ConnectionStrings` | Your SQL Server, user and password. For a server that is not in Azure, use `TrustServerCertificate=True`. In JSON a `\` is written `\\`, for example `PC\\SQLEXPRESS`. |
| `EncryptionKey` | At least 32 random letters and numbers that you make up. **Keep a copy.** It protects your clients' database passwords, and without it you have to enter them again. |
| `SigningKey` | Another 32 or more random letters and numbers, different from the first. |
| `Email`, `Password` under `PanelAdmin` | Your sign in for the panel. |

The site does not start while a key still says `CHANGE_ME`.

### 4. Create the site in IIS Manager

1. **Application Pools** → **Add Application Pool**. Name `FleetPilot`, .NET CLR version
   **No Managed Code** → OK.
2. **Sites** → **Add Website**. Name `FleetPilot`, application pool `FleetPilot`, physical path
   `C:\inetpub\fleetpilot`, type `http`, port `5080` → OK.
3. Let the site write to its data folder: in File Explorer, right-click `C:\FleetPilotData` →
   **Properties** → **Security** → **Edit** → **Add**. Click **Locations** and choose this computer, type
   `IIS AppPool\FleetPilot`, **OK**, tick **Modify**, **OK**.

### 5. Open it

In IIS Manager, select the site and click **Browse**, or go to http://localhost:5080. The home page
opens; choose **Clients** to sign in. The first time can take half a minute.

For real use, add an **https** binding with a certificate under **Bindings**, because passwords would
otherwise travel unencrypted. Firewall and Azure details are in
[DEPLOY_IIS_AZURE_SQL.md](DEPLOY_IIS_AZURE_SQL.md).

### Updating later

Stop the site in IIS Manager, copy the new files over the old ones **except
`appsettings.Production.json`**, and start it. Then press **Update tables** on each client in the panel.

---

## B. Visual Studio

1. Open `backend\FleetPilot.sln` in Visual Studio 2022 with the *ASP.NET and web development* workload.
2. Open `appsettings.json` in the `FleetPilot.Api` project and set `Master` under `ConnectionStrings` to
   your SQL Server. This is the only place for it. Examples:
   - SQL user: `Server=MY-PC\\SQLEXPRESS;Database=FleetPilotMaster;User Id=sa;Password=...;TrustServerCertificate=True`
   - Your Windows account: `Server=MY-PC\\SQLEXPRESS;Database=FleetPilotMaster;Trusted_Connection=True;TrustServerCertificate=True`
3. Click the small arrow next to the green Run button and choose **IIS Express**. The profiles called
   `http` and `https` are the ones that open a command window.
4. Press **F5**. The home page opens in your browser. Choose **Clients** and sign in with `owner@fleetpilot.local` and
   `ChangeMe123!`, then change the password.

**To publish to IIS from here:** right-click the `FleetPilot.Api` project → **Publish** → **Folder**,
choose a folder → **Publish**. Copy the result to `C:\inetpub\fleetpilot` as in A.2. This does not include
`appsettings.Production.json`; keep the one on the server.

---

## If it does not open

| You see | Do |
| --- | --- |
| **The panel can't connect to its database** | The page says what SQL Server answered and what to check. |
| **HTTP 500.19** | The Hosting Bundle is missing, or IIS was installed after it. Install it again and choose *Repair*. |
| **HTTP 500.30** | The site could not start. Open the newest file in `C:\FleetPilotData\logs`. If there is none, open **Event Viewer** → Windows Logs → **Application** and read the newest error. It is usually a key that still says `CHANGE_ME` or is too short. |
| **Login failed for user** | The SQL user or password is wrong, or the user has no access to `FleetPilotMaster`. |
| **Port already in use** | Something else uses 5080. Stop it, or choose another port. |

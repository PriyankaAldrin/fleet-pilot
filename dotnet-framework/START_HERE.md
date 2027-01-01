# Fleet Pilot for .NET Framework 4.8

A normal ASP.NET website in C#. It runs in the browser; there is no command window.

## Run it in Visual Studio

You need Visual Studio 2019 or 2022 with the **ASP.NET and web development** workload and the
**.NET Framework 4.8 targeting pack** (both are tick boxes in the Visual Studio Installer).

1. Right-click the zip, choose **Properties**, tick **Unblock**, then extract it.
2. Double-click `FleetPilot.Framework.sln`.
3. Open `Web.config` and put your SQL Server name, user and password in the `Master` connection string.
   This is the only place for it. Use the same details that work in SQL Server Management Studio.
4. Press **Ctrl+F5**. Visual Studio downloads the packages the first time, then the home page opens.
5. Choose **Clients** and sign in with `owner@fleetpilot.local` and `ChangeMe123!`, then **Change password**.

The site creates the `FleetPilotMaster` database and its tables on first use. On Azure SQL, create an empty
`FleetPilotMaster` database yourself first. To run the script by hand instead, use
`FleetPilot.Web/App_Data/Sql/1-Master.sql`.

## Add a client

1. **Clients**, **Add client**: type the name, a short code, and the client's own SQL Server and database. **Save**.
2. **Test connection**.
3. Fill in the client's first admin and choose **Set up tables**. They are added in a separate `fleetpilot`
   schema, and the client's existing tables are not changed.

## Use the client's own drivers, vehicles and time table

1. **Clients**, open the client, go to step **4**, choose **Use the client's own tables**.
2. The names of `tbl_Mst_Driver`, `tbl_Mst_Vehicle` and `tbl_Driver_Monitoring` are filled in. For a client with other
   names, open **Table and column names** and change them.
3. Choose **Check and save**. It shows how many drivers and vehicles were found, and how many drivers can't sign in because
   their number is missing or used twice.

Drivers then sign in with the client code, their `DriverNo` and the `Password` from `tbl_Mst_Driver`. Starting work adds a row
to `tbl_Driver_Monitoring` with the vehicle, in time and odometer; signing out fills in the out time and odometer of that row.
Hours are in the app's reports and can be calculated from `LoginTime` and `LogoutTime`.

The structure of these tables is never changed. Drivers and vehicles are only read, and only rows added by this site are updated.
The database user needs to read the first two tables, and to read, add and update in `tbl_Driver_Monitoring`.
Add, rename and remove drivers and vehicles in the dispatch system; the app follows within a minute.

## Put it on IIS

1. On the server, open **Server Manager**, **Add Roles and Features**, and tick
   **Web Server (IIS) > Application Development > ASP.NET 4.x**. Install the **.NET Framework 4.8 Runtime**
   if it is missing (it supports Windows Server 2012 R2 and later).
2. In Visual Studio, right-click **FleetPilot.Web**, choose **Publish**, **Folder**, then **Publish**.
   Copy that folder to the server, for example to `C:\inetpub\fleetpilot`.
3. In the copied `Web.config`, check the connection string and replace `EncryptionKey` and `JwtSigningKey` with your
   own random text of 32 or more characters. With the sample keys, the site only opens on the server itself.
   Keep a copy of `EncryptionKey`.
4. In **IIS Manager**, right-click **Sites**, **Add Website**: pick the folder, a name and a port or host name.
5. In **Application Pools**, the site's pool must be **.NET CLR v4.0** and **Integrated**.
6. In File Explorer, right-click the site's `App_Data` folder, **Properties**, **Security**, **Edit**, **Add**, type
   `IIS AppPool\` followed by the pool's name, and tick **Modify**. Odometer photos are saved there.
7. Select the site and choose **Browse**.

When you publish a new version, keep the server's `Web.config` and `App_Data` (the photos).

Use HTTPS before other people sign in. If the page says the panel can't open yet, it lists what to check.
Changing `EncryptionKey` later means entering every client's database password again.

## Connect the dispatch system and the phone app

- **Dispatch system:** open the client in the panel, choose **Create new key**, and send bookings as shown on the site's
  **API** page. [docs/DISPATCH_INTEGRATION.md](https://github.com/PriyankaAldrin/fleet-pilot/blob/claude/project-thread-p9wcfl/docs/DISPATCH_INTEGRATION.md)
  has a C# class to copy.
- **Phone app:** the addresses and answers are the same as in the .NET 8 version, so the app only needs this site's address.
  Use the IIS site with your own keys: with the sample keys, the site refuses other devices.
- To build the iPhone and Android apps, see `BUILD_THE_APPS.md`.
- For a client without its own driver table, each admin adds drivers in the app. A driver's **dispatch code** must match the code your dispatch system sends.

If something goes wrong in the API, the reason is in `App_Data/Logs`.

Not included, compared with the .NET 8 version: reading odometer photos on the server and keeping photos in Azure
storage. Both were optional and off.

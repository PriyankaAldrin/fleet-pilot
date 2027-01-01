using System;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Entity;
using System.Data.Entity.SqlServer;

namespace FleetPilot.Web.Platform
{
    /// <summary>A company that uses the app. Its drivers, bookings and shifts live in its own database.</summary>
    [Table("Clients", Schema = "panel")]
    public class Client
    {
        public int Id { get; set; }
        /// <summary>Short code typed on the app's sign in screen, e.g. "royal-limo".</summary>
        public string Code { get; set; }
        public string Name { get; set; }
        public string TimeZone { get; set; }
        /// <summary>Encrypted with EncryptionKey. Never shown or logged.</summary>
        public string ConnectionStringEncrypted { get; set; }
        /// <summary>SHA-256 of the dispatch key. The key itself is shown once and not stored.</summary>
        public string ApiKeyHash { get; set; }
        [Column(TypeName = "datetime2")] public DateTime? ApiKeyCreatedAt { get; set; }
        [Column(TypeName = "datetime2")] public DateTime? TablesReadyAt { get; set; }
        public bool IsActive { get; set; }
        /// <summary>A TableMap as JSON when the client's own driver, vehicle and time tables are used.</summary>
        public string ExistingTables { get; set; }
        [Column(TypeName = "datetime2")] public DateTime CreatedAt { get; set; }
    }

    /// <summary>Someone who can sign in to the client panel. Not related to any client's own users.</summary>
    [Table("PanelUsers", Schema = "panel")]
    public class PanelUser
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Email { get; set; }
        public string PasswordHash { get; set; }
        [Column(TypeName = "datetime2")] public DateTime CreatedAt { get; set; }
    }

    public class MasterDb : DbContext
    {
        static MasterDb() => Database.SetInitializer<MasterDb>(null); // the tables come from App_Data/Sql

        public MasterDb() : base(Settings.MasterConnection) { }

        public DbSet<Client> Clients { get; set; }
        public DbSet<PanelUser> PanelUsers { get; set; }
    }

    public class SqlServerConfiguration : DbConfiguration
    {
        public SqlServerConfiguration()
        {
            SetProviderServices("System.Data.SqlClient", SqlProviderServices.Instance);
            SetDefaultConnectionFactory(new System.Data.Entity.Infrastructure.SqlConnectionFactory());
        }
    }
}

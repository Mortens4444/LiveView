using Microsoft.Data.SqlClient;
using System;
using System.Collections.Generic;

namespace LiveView.Services
{
    /// <summary>The parts of a connection string shown in the general options. The keywords may have any of their names (e.g. Server or Data Source), or may be missing.</summary>
    public class ConnectionStringParts
    {
        public string DataSource { get; private set; } = String.Empty;

        public string DatabaseName { get; private set; } = String.Empty;

        public bool IntegratedSecurity { get; private set; }

        public string Username { get; private set; } = String.Empty;

        public string Password { get; private set; } = String.Empty;

        public bool Encrypt { get; private set; }

        public bool Pooling { get; private set; }

        /// <summary>Everything is empty when the connection string is missing or it is not valid (LiveView runs in in-memory mode then).</summary>
        public static ConnectionStringParts Parse(string connectionString)
        {
            try
            {
                var builder = new SqlConnectionStringBuilder(connectionString ?? String.Empty);
                return new ConnectionStringParts
                {
                    DataSource = builder.DataSource,
                    DatabaseName = builder.InitialCatalog,
                    IntegratedSecurity = builder.IntegratedSecurity,
                    Username = builder.UserID,
                    Password = builder.Password,
                    Encrypt = builder.Encrypt != SqlConnectionEncryptOption.Optional,
                    Pooling = builder.Pooling
                };
            }
            catch (Exception ex) when (ex is ArgumentException || ex is FormatException || ex is KeyNotFoundException)
            {
                return new ConnectionStringParts();
            }
        }
    }
}

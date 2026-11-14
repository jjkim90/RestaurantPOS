using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using System.IO;

namespace RestaurantPOS.Data.Context
{
    /// <summary>사용할 데이터베이스 프로바이더와 연결 문자열.</summary>
    public sealed record DatabaseTarget(string Provider, string ConnectionString)
    {
        public bool IsSqlite => Provider == RestaurantDatabase.SqliteProvider;

        /// <summary>화면에 보여 줄 위치. SQLite는 파일 경로, SQL Server는 서버와 데이터베이스 이름.</summary>
        public string Location
        {
            get
            {
                if (IsSqlite)
                {
                    return new SqliteConnectionStringBuilder(ConnectionString).DataSource;
                }

                var builder = new System.Data.Common.DbConnectionStringBuilder { ConnectionString = ConnectionString };
                var server = Find(builder, "Server", "Data Source");
                var database = Find(builder, "Database", "Initial Catalog");
                return $"{server} / {database}";
            }
        }

        private static string Find(System.Data.Common.DbConnectionStringBuilder builder, params string[] keys)
        {
            foreach (var key in keys)
            {
                if (builder.TryGetValue(key, out var value) && value is not null)
                {
                    return value.ToString() ?? "?";
                }
            }

            return "?";
        }
    }

    /// <summary>
    /// 설정값(Database:Provider, ConnectionStrings)을 EF Core 구성으로 옮긴다.
    /// 아무 설정이 없으면 %LocalAppData%\RestaurantPOS\pos.db SQLite 파일을 쓰므로 설치 없이 바로 실행된다.
    /// </summary>
    public static class RestaurantDatabase
    {
        public const string SqliteProvider = "Sqlite";
        public const string SqlServerProvider = "SqlServer";

        public const string DefaultSqlServerConnection =
            @"Server=.\SQLEXPRESS;Database=RestaurantPOS;Integrated Security=true;TrustServerCertificate=true;";

        public static string DefaultSqlitePath { get; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RestaurantPOS", "pos.db");

        /// <summary>프로바이더 이름이 비어 있으면 SQLite, 연결 문자열이 비어 있으면 프로바이더별 기본값을 쓴다.</summary>
        public static DatabaseTarget Resolve(string? provider, string? connectionString)
        {
            var name = string.IsNullOrWhiteSpace(provider) ? SqliteProvider : provider.Trim();
            var hasConnection = !string.IsNullOrWhiteSpace(connectionString);

            if (name.Equals(SqliteProvider, StringComparison.OrdinalIgnoreCase))
            {
                return new DatabaseTarget(SqliteProvider, hasConnection ? connectionString! : $"Data Source={DefaultSqlitePath}");
            }

            if (name.Equals(SqlServerProvider, StringComparison.OrdinalIgnoreCase))
            {
                return new DatabaseTarget(SqlServerProvider, hasConnection ? connectionString! : DefaultSqlServerConnection);
            }

            throw new InvalidOperationException(
                $"Database:Provider 값 '{provider}'을(를) 알 수 없습니다. {SqliteProvider} 또는 {SqlServerProvider}를 지정하세요.");
        }

        public static DbContextOptions<RestaurantContext> BuildOptions(DatabaseTarget target)
        {
            var builder = new DbContextOptionsBuilder<RestaurantContext>();
            if (target.IsSqlite)
            {
                EnsureSqliteFolder(target.ConnectionString);
                builder.UseSqlite(target.ConnectionString);
            }
            else
            {
                builder.UseSqlServer(target.ConnectionString);
            }

            return builder.Options;
        }

        private static void EnsureSqliteFolder(string connectionString)
        {
            var settings = new SqliteConnectionStringBuilder(connectionString);
            if (settings.Mode == SqliteOpenMode.Memory || string.IsNullOrEmpty(settings.DataSource) || settings.DataSource == ":memory:")
            {
                return;
            }

            var folder = Path.GetDirectoryName(Path.GetFullPath(settings.DataSource));
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }
        }
    }
}

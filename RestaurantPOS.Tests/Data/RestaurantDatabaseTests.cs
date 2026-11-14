using System.IO;
using RestaurantPOS.Data.Context;

namespace RestaurantPOS.Tests.Data
{
    /// <summary>Database:Provider와 연결 문자열 해석.</summary>
    public sealed class RestaurantDatabaseTests
    {
        [Fact]
        public void 아무_설정이_없으면_LocalAppData의_SQLite_파일을_쓴다()
        {
            var target = RestaurantDatabase.Resolve(null, null);

            Assert.True(target.IsSqlite);
            Assert.Equal(RestaurantDatabase.DefaultSqlitePath, target.Location);
            Assert.EndsWith(Path.Combine("RestaurantPOS", "pos.db"), target.Location);
        }

        [Fact]
        public void 프로바이더_이름은_대소문자와_공백을_가리지_않는다()
        {
            var target = RestaurantDatabase.Resolve("  sqlserver ", null);

            Assert.Equal(RestaurantDatabase.SqlServerProvider, target.Provider);
            Assert.Equal(RestaurantDatabase.DefaultSqlServerConnection, target.ConnectionString);
            Assert.Equal(@".\SQLEXPRESS / RestaurantPOS", target.Location);
        }

        [Fact]
        public void 연결_문자열이_있으면_그대로_쓴다()
        {
            var target = RestaurantDatabase.Resolve("Sqlite", "Data Source=C:/demo/pos-test.db");

            Assert.Equal("C:/demo/pos-test.db", target.Location);
        }

        [Fact]
        public void 알_수_없는_프로바이더는_원인을_알려_주는_예외를_낸다()
        {
            var error = Assert.Throws<InvalidOperationException>(() => RestaurantDatabase.Resolve("Oracle", null));

            Assert.Contains("Oracle", error.Message);
        }
    }
}

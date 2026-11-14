using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using RestaurantPOS.Data.Context;

namespace RestaurantPOS.Tests.Infrastructure
{
    /// <summary>
    /// 테스트마다 새로 만드는 SQLite 인메모리 DB. 앱과 같은 프로바이더·모델(금액 정수 변환, 저장 시각 인터셉터)을 쓰고,
    /// 연결을 열어 둔 동안만 유지된다. 여러 DbContext가 같은 연결을 공유하므로 "다시 읽기"를 검증할 수 있다.
    /// </summary>
    public sealed class SqliteTestDatabase : IDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly DbContextOptions<RestaurantContext> _options;

        public SqliteTestDatabase(params IInterceptor[] interceptors)
        {
            _connection = new SqliteConnection("Data Source=:memory:");
            _connection.Open();

            var builder = new DbContextOptionsBuilder<RestaurantContext>().UseSqlite(_connection);
            if (interceptors.Length > 0)
            {
                builder.AddInterceptors(interceptors);
            }

            _options = builder.Options;

            using var context = CreateContext();
            context.Database.EnsureCreated();
        }

        public RestaurantContext CreateContext() => new(_options);

        public void Dispose() => _connection.Dispose();
    }
}

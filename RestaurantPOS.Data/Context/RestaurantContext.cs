using Microsoft.EntityFrameworkCore;
using RestaurantPOS.Core.Entities;

namespace RestaurantPOS.Data.Context
{
    public class RestaurantContext : DbContext
    {
        public RestaurantContext(DbContextOptions<RestaurantContext> options)
            : base(options)
        {
        }

        public DbSet<DailyOrderSequence> DailyOrderSequences => Set<DailyOrderSequence>();
        public DbSet<Space> Spaces { get; set; }
        public DbSet<Table> Tables { get; set; }
        public DbSet<Category> Categories { get; set; }
        public DbSet<MenuItem> MenuItems { get; set; }
        public DbSet<Order> Orders { get; set; }
        public DbSet<OrderDetail> OrderDetails { get; set; }
        public DbSet<PaymentTransaction> PaymentTransactions { get; set; }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            // 생성·수정 시각은 DB 기본값 대신 저장 직전에 채운다(프로바이더와 무관하게 같은 동작).
            optionsBuilder.AddInterceptors(AuditTimestampInterceptor.Instance);
        }

        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            if (Database.IsSqlite())
            {
                // SQLite에는 decimal 형식이 없어 TEXT로 저장되고 DB에서 비교·정렬·합계를 할 수 없다.
                // 원화 금액은 소수점이 없으므로 정수(원)로 저장한다.
                configurationBuilder.Properties<decimal>().HaveConversion<long>();
            }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<DailyOrderSequence>().HasKey(s => s.Day);
            modelBuilder.Entity<DailyOrderSequence>().Property(s => s.Day).ValueGeneratedNever();

            // Apply all configurations
            modelBuilder.ApplyConfigurationsFromAssembly(typeof(RestaurantContext).Assembly);
        }
    }
}

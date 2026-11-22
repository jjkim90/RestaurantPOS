using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using RestaurantPOS.Core.Entities;
using RestaurantPOS.Core.Interfaces;
using RestaurantPOS.Data.Context;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace RestaurantPOS.Data.Repositories
{
    public class UnitOfWork : IUnitOfWork
    {
        private readonly RestaurantContext _context;
        private readonly Dictionary<Type, object> _repositories;
        private IDbContextTransaction? _transaction;

        public UnitOfWork(RestaurantContext context)
        {
            _context = context;
            _repositories = new Dictionary<Type, object>();
        }

        public IRepository<Space> SpaceRepository => Repository<Space>();
        public IRepository<Table> TableRepository => Repository<Table>();
        public IRepository<Category> CategoryRepository => Repository<Category>();
        public IRepository<MenuItem> MenuItemRepository => Repository<MenuItem>();
        public IRepository<Order> OrderRepository => Repository<Order>();
        public IRepository<OrderDetail> OrderDetailRepository => Repository<OrderDetail>();
        public IRepository<PaymentTransaction> PaymentTransactionRepository => Repository<PaymentTransaction>();

        public IRepository<T> Repository<T>() where T : class
        {
            var type = typeof(T);
            
            if (!_repositories.ContainsKey(type))
            {
                var repositoryInstance = new GenericRepository<T>(_context);
                _repositories.Add(type, repositoryInstance);
            }

            return (IRepository<T>)_repositories[type];
        }

        public async Task<int> SaveChangesAsync()
        {
            return await _context.SaveChangesAsync();
        }

        public async Task BeginTransactionAsync()
        {
            _transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        }

        // SQLite starts an immediate write transaction. SQL Server needs a common lock before
        // reading the active order or importing the first counter for the day.
        public async Task LockOrderCreationAsync()
        {
            if (_transaction == null) throw new InvalidOperationException("주문 생성 트랜잭션이 필요합니다.");
            if (_context.Database.IsSqlServer())
                await _context.Database.ExecuteSqlRawAsync(
                    "DECLARE @result int; EXEC @result = sp_getapplock @Resource='RestaurantPOS.OrderCreation', @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=15000; IF @result < 0 THROW 50001, 'Order creation lock unavailable', 1;");
        }

        public async Task<string> ReserveOrderNumberAsync(DateTime date)
        {
            var prefix = date.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture) + "-";
            var day = date.Year * 10000 + date.Month * 100 + date.Day;
            var sequence = _context.DailyOrderSequences.Where(s => s.Day == day);
            int next;
            if (await sequence.ExecuteUpdateAsync(set => set.SetProperty(s => s.LastNumber, s => s.LastNumber + 1)) == 1)
            {
                next = await sequence.Select(s => s.LastNumber).SingleAsync();
            }
            else
            {
                var numbers = await _context.Orders.Where(o => o.OrderNumber.StartsWith(prefix))
                    .Select(o => o.OrderNumber).ToListAsync();
                next = checked(numbers.Select(n => int.TryParse(n.AsSpan(prefix.Length), out var value) ? value : 0)
                    .DefaultIfEmpty(0).Max() + 1);
                _context.DailyOrderSequences.Add(new DailyOrderSequence { Day = day, LastNumber = next });
                await _context.SaveChangesAsync();
            }
            return $"{prefix}{next:D3}";
        }

        public async Task CommitTransactionAsync()
        {
            if (_transaction != null)
            {
                await _transaction.CommitAsync();
                await _transaction.DisposeAsync();
                _transaction = null;
            }
        }

        public async Task RollbackTransactionAsync()
        {
            if (_transaction != null)
            {
                await _transaction.RollbackAsync();
                await _transaction.DisposeAsync();
                _transaction = null;
            }

            // DB만 되돌리면 컨텍스트에는 수정 중인 엔티티가 그대로 남아, 같은 컨텍스트의 다음 저장 때
            // 실패한 변경(예: 실패한 결제 기록)이 함께 저장된다. 화면들이 컨텍스트를 함께 쓰므로 여기서 비운다.
            _context.ChangeTracker.Clear();
        }

        public void ClearChangeTracker()
        {
            _context.ChangeTracker.Clear();
        }

        public void Dispose()
        {
            _transaction?.Dispose();
            _context.Dispose();
        }
    }
}
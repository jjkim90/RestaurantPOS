using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.Enums;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace RestaurantPOS.Core.Interfaces
{
    public interface ITableService
    {
        // Space Management
        Task<IEnumerable<SpaceDto>> GetAllSpacesAsync();
        Task<SpaceDto> GetSpaceByIdAsync(int spaceId);
        Task<SpaceDto> CreateSpaceAsync(CreateSpaceDto createSpaceDto);
        Task<SpaceDto> UpdateSpaceAsync(int spaceId, UpdateSpaceDto updateSpaceDto);
        Task<bool> DeleteSpaceAsync(int spaceId);
        Task<bool> CanDeleteSpaceAsync(int spaceId);

        // Table Management
        Task<IEnumerable<TableDto>> GetTablesBySpacesAsync(int[] spaceIds);
        Task<IEnumerable<TableDto>> GetTablesBySpaceAsync(int spaceId);
        Task<TableDto> GetTableByIdAsync(int tableId);
        Task<TableDto> CreateTableAsync(CreateTableDto createTableDto);
        Task<TableDto> UpdateTableAsync(int tableId, UpdateTableDto updateTableDto);
        Task<bool> DeleteTableAsync(int tableId);
        Task<bool> UpdateTableStatusAsync(int tableId, TableStatus newStatus);
        
        // Table Status Management
        /// <summary>
        /// 포장·배달·대기 주문을 받을 자리. 비어 있는 자리가 있으면 번호가 가장 작은 것을 돌려주고,
        /// 모두 쓰는 중이면 다음 번호의 자리를 새로 만든다. kind는 "포장", "배달", "대기" 중 하나다.
        /// </summary>
        Task<TableDto> GetOrCreateSystemSlotAsync(string kind);

        Task<bool> OccupyTableAsync(int tableId, int? orderId = null);
        Task<bool> ReleaseTableAsync(int tableId);
        Task<bool> ReserveTableAsync(int tableId, TableReservationDto reservationDto);
        Task<bool> SetTableCleaningAsync(int tableId);
        
        // Validation
        Task<bool> IsTableAvailableAsync(int tableId);
        Task<bool> IsSpaceNameUniqueAsync(string spaceName, int? excludeSpaceId = null);
        Task<bool> IsTableNameUniqueInSpaceAsync(string tableName, int spaceId, int? excludeTableId = null);
    }
}
using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.Entities;
using Riok.Mapperly.Abstractions;

namespace RestaurantPOS.Services.Mappings
{
    /// <summary>
    /// 엔티티와 DTO 사이의 매핑. Mapperly가 컴파일 시점에 코드를 생성한다(AutoMapper 프로필 대체).
    /// 탐색 속성에서 가져오는 값은 직접 채워서, Include가 빠져도 예외 대신 빈 값이 되게 한다.
    /// 이전 AutoMapper 동작과 같다.
    /// </summary>
    [Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
    public static partial class DtoMapper
    {
        // 공간·테이블
        [MapperIgnoreTarget(nameof(SpaceDto.TableCount))]
        public static partial SpaceDto ToDto(this Space source);

        [MapperIgnoreTarget(nameof(TableDto.SpaceName))]
        [MapperIgnoreTarget(nameof(TableDto.CurrentOrderAmount))]
        [MapperIgnoreTarget(nameof(TableDto.CurrentOrderId))]
        [MapperIgnoreTarget(nameof(TableDto.OccupiedSince))]
        [MapperIgnoreTarget(nameof(TableDto.LastOrderAt))]
        [MapperIgnoreTarget(nameof(TableDto.CurrentOrderDetails))]
        public static partial TableDto ToDto(this Table source);

        // 주문
        [UserMapping(Default = true)]
        public static OrderDTO ToDto(this Order source)
        {
            var dto = MapOrder(source);
            dto.TableName = source.Table?.TableName ?? string.Empty;
            return dto;
        }

        [UserMapping(Default = true)]
        public static OrderDetailDTO ToDto(this OrderDetail source)
        {
            var dto = MapOrderDetail(source);
            dto.MenuItemName = source.SoldItemName ?? source.MenuItem?.ItemName ?? string.Empty;
            return dto;
        }

        [MapperIgnoreTarget(nameof(PaymentTransactionDTO.HasReplacement))]
        public static partial PaymentTransactionDTO ToDto(this PaymentTransaction source);

        // 메뉴
        [UserMapping(Default = true)]
        public static CategoryDto ToDto(this Category source)
        {
            var dto = MapCategory(source);
            // 같은 DbContext가 이미 추적 중인 메뉴는 필터한 Include에도 다시 붙으므로, 삭제한 메뉴는 여기서 뺀다.
            dto.MenuItemCount = source.MenuItems?.Count(m => !m.IsDeleted) ?? 0;
            return dto;
        }

        [UserMapping(Default = true)]
        public static MenuItemDto ToDto(this MenuItem source)
        {
            var dto = MapMenuItem(source);
            dto.CategoryName = source.Category?.CategoryName ?? string.Empty;
            return dto;
        }

        [MapperIgnoreTarget(nameof(Category.MenuItems))]
        [MapperIgnoreTarget(nameof(Category.CreatedAt))]
        [MapperIgnoreTarget(nameof(Category.IsDeleted))]
        [MapperIgnoreTarget(nameof(Category.DeletedAt))]
        public static partial Category ToEntity(this CategoryDto source);

        [MapperIgnoreTarget(nameof(MenuItem.Category))]
        [MapperIgnoreTarget(nameof(MenuItem.OrderDetails))]
        [MapperIgnoreTarget(nameof(MenuItem.CreatedAt))]
        [MapperIgnoreTarget(nameof(MenuItem.IsDeleted))]
        [MapperIgnoreTarget(nameof(MenuItem.DeletedAt))]
        public static partial MenuItem ToEntity(this MenuItemDto source);

        [MapperIgnoreTarget(nameof(OrderDTO.RetryOfTransactionId))]
        [MapperIgnoreTarget(nameof(OrderDTO.TableName))]
        private static partial OrderDTO MapOrder(Order source);

        [MapperIgnoreTarget(nameof(OrderDetailDTO.MenuItemName))]
        private static partial OrderDetailDTO MapOrderDetail(OrderDetail source);

        [MapperIgnoreTarget(nameof(CategoryDto.MenuItemCount))]
        private static partial CategoryDto MapCategory(Category source);

        [MapperIgnoreTarget(nameof(MenuItemDto.CategoryName))]
        private static partial MenuItemDto MapMenuItem(MenuItem source);
    }
}

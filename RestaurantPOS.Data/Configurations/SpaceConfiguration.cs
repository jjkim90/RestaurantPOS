using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RestaurantPOS.Core.Entities;

namespace RestaurantPOS.Data.Configurations
{
    public class SpaceConfiguration : IEntityTypeConfiguration<Space>
    {
        public void Configure(EntityTypeBuilder<Space> builder)
        {
            builder.ToTable("Spaces");

            builder.HasKey(s => s.SpaceId);

            builder.Property(s => s.SpaceId)
                .ValueGeneratedOnAdd();

            builder.Property(s => s.SpaceName)
                .IsRequired()
                .HasMaxLength(50);

            builder.HasIndex(s => new { s.SpaceName, s.IsDeleted })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0");

            // Soft delete configuration
            builder.Property(s => s.DeletedAt)
                .IsRequired(false);

            // Global query filter for soft delete
            builder.HasQueryFilter(s => !s.IsDeleted);
        }
    }
}
using Catalog.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Catalog.Dal.Configurations;

public class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> b)
    {
        b.ToTable("Products", t =>
        {
            t.HasCheckConstraint("CK_Products_Price", "[Price] > 0");
            t.HasCheckConstraint("CK_Products_Stock", "[AvailableStock] >= 0");
        });
        b.HasKey(p => p.Id);
        b.Property(p => p.Sku).IsRequired().HasMaxLength(50);
        b.Property(p => p.Name).IsRequired().HasMaxLength(200);
        b.Property(p => p.Price).HasColumnType("decimal(18,2)");
        b.Property(p => p.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
        b.HasIndex(p => p.Sku).IsUnique();                       // перевірка унікальності SKU
        b.HasIndex(p => p.Name);                                  // пошук за назвою
        b.HasIndex(p => new { p.CategoryId, p.Price });           // фільтр категорія + ціна

        b.HasOne(p => p.Category).WithMany(c => c.Products)       // 1:N
         .HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(p => p.Brand).WithMany()
         .HasForeignKey(p => p.BrandId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne(p => p.Detail).WithOne()                         // 1:1
         .HasForeignKey<ProductDetail>(d => d.ProductId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(p => p.ProductTags).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public class ProductDetailConfiguration : IEntityTypeConfiguration<ProductDetail>
{
    public void Configure(EntityTypeBuilder<ProductDetail> b)
    {
        b.ToTable("ProductDetails", t => t.HasCheckConstraint("CK_ProductDetails_Warranty", "[WarrantyMonths] BETWEEN 0 AND 120"));
        b.HasKey(d => d.ProductId);                               // PK = FK
        b.Property(d => d.Description).HasMaxLength(2000);
        b.Property(d => d.WarrantyMonths).HasDefaultValue(12);
    }
}

public class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> b)
    {
        b.ToTable("Categories");
        b.HasKey(c => c.Id);
        b.Property(c => c.Name).IsRequired().HasMaxLength(100);
        b.Property(c => c.Slug).IsRequired().HasMaxLength(100);
        b.HasIndex(c => c.Name).IsUnique();
        b.HasIndex(c => c.Slug).IsUnique();
        // статичний сідінг довідника з фіксованими Id
        b.HasData(
            new Category { Id = 1, Name = "Ноутбуки", Slug = "laptops" },
            new Category { Id = 2, Name = "Периферія", Slug = "peripherals" },
            new Category { Id = 3, Name = "Монітори", Slug = "monitors" });
    }
}

public class BrandConfiguration : IEntityTypeConfiguration<Brand>
{
    public void Configure(EntityTypeBuilder<Brand> b)
    {
        b.ToTable("Brands");
        b.Property(x => x.Name).IsRequired().HasMaxLength(100);
        b.HasIndex(x => x.Name).IsUnique();
        b.HasData(new Brand { Id = 1, Name = "Lenovo" }, new Brand { Id = 2, Name = "Logitech" }, new Brand { Id = 3, Name = "Dell" });
    }
}

public class TagConfiguration : IEntityTypeConfiguration<Tag>
{
    public void Configure(EntityTypeBuilder<Tag> b)
    {
        b.ToTable("Tags");
        b.Property(x => x.Name).IsRequired().HasMaxLength(50);
        b.HasIndex(x => x.Name).IsUnique();
        b.HasData(new Tag { Id = 1, Name = "new" }, new Tag { Id = 2, Name = "sale" }, new Tag { Id = 3, Name = "gaming" });
    }
}

public class ProductTagConfiguration : IEntityTypeConfiguration<ProductTag>
{
    public void Configure(EntityTypeBuilder<ProductTag> b)
    {
        b.ToTable("ProductTags");
        b.HasKey(pt => new { pt.ProductId, pt.TagId });           // складений ключ
        b.Property(pt => pt.AddedAt).HasDefaultValueSql("SYSUTCDATETIME()");
        b.HasIndex(pt => new { pt.TagId, pt.AddedAt });           // «нещодавно додані з тегом»
        b.HasOne(pt => pt.Product).WithMany(p => p.ProductTags).HasForeignKey(pt => pt.ProductId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(pt => pt.Tag).WithMany(t => t.ProductTags).HasForeignKey(pt => pt.TagId).OnDelete(DeleteBehavior.Cascade);
    }
}

using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Crm.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LealControl.Modules.Crm.Infrastructure.Persistence.Configurations;

internal sealed class CompanySettingsConfiguration : IEntityTypeConfiguration<CompanySettings>
{
    public void Configure(EntityTypeBuilder<CompanySettings> builder)
    {
        builder.ToTable("tenant_settings", "public");

        builder.HasKey(s => s.TenantId);

        builder.Property(s => s.TenantId)
            .HasConversion(id => id.Value, value => new TenantId(value));

        builder.Property(s => s.LegalName).HasMaxLength(256).IsRequired();
        builder.Property(s => s.TradeName).HasMaxLength(256);
        builder.Property(s => s.DocumentType).HasMaxLength(20).IsRequired();
        builder.Property(s => s.DocumentNumber).HasMaxLength(20).IsRequired();
        builder.Property(s => s.TaxCondition).HasMaxLength(64).IsRequired();
        builder.Property(s => s.IibbRegime).HasMaxLength(64).IsRequired();
        builder.Property(s => s.IibbNumber).HasMaxLength(64);
        builder.Property(s => s.ActivityStartDate).HasMaxLength(32);
        builder.Property(s => s.Email).HasMaxLength(128);
        builder.Property(s => s.Phone).HasMaxLength(64);
        builder.Property(s => s.WhatsApp).HasMaxLength(64);
        builder.Property(s => s.Website).HasMaxLength(256);
        builder.Property(s => s.FiscalStreet).HasMaxLength(256);
        builder.Property(s => s.FiscalCity).HasMaxLength(128);
        builder.Property(s => s.FiscalProvince).HasMaxLength(64);
        builder.Property(s => s.FiscalPostalCode).HasMaxLength(20);
        builder.Property(s => s.ArcaEnvironment).HasMaxLength(32).IsRequired();
        builder.Property(s => s.ArcaSignerCuit).HasMaxLength(20);
        builder.Property(s => s.BankName).HasMaxLength(128);
        builder.Property(s => s.BankCbu).HasMaxLength(64);
        builder.Property(s => s.BankAlias).HasMaxLength(64);
        builder.Property(s => s.DefaultWarranty).HasMaxLength(256);
        builder.Property(s => s.DefaultPaymentTerms).HasMaxLength(256);
        builder.Property(s => s.DefaultQuoteValidDays).IsRequired();
        builder.Property(s => s.DefaultDeliveryDays).IsRequired();
        builder.Property(s => s.DocumentTemplatesJson);
        builder.Property(s => s.CreatedAtUtc);
        builder.Property(s => s.UpdatedAtUtc);
    }
}

internal sealed class TenantUserConfiguration : IEntityTypeConfiguration<TenantUser>
{
    public void Configure(EntityTypeBuilder<TenantUser> builder)
    {
        builder.ToTable("tenant_users", "public");

        builder.HasKey(u => u.Id);

        builder.Property(u => u.TenantId)
            .HasConversion(id => id.Value, value => new TenantId(value));

        builder.Property(u => u.FullName).HasMaxLength(128).IsRequired();
        builder.Property(u => u.Email).HasMaxLength(128).IsRequired();
        builder.Property(u => u.Username).HasMaxLength(40).IsRequired(false);
        builder.Property(u => u.Role).HasMaxLength(64).IsRequired();
        builder.Property(u => u.PasswordHash).HasMaxLength(256).IsRequired(false);
        builder.Property(u => u.LastLoginUtc).IsRequired(false);
        builder.Property(u => u.ProfileId).IsRequired(false);
        builder.Property(u => u.PermissionOverridesJson).IsRequired(false);
        builder.Property(u => u.PersonId).IsRequired(false);
    }
}

internal sealed class PermissionProfileConfiguration : IEntityTypeConfiguration<PermissionProfile>
{
    public void Configure(EntityTypeBuilder<PermissionProfile> builder)
    {
        builder.ToTable("permission_profiles", "public");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.TenantId).HasConversion(id => id.Value, value => new TenantId(value));
        builder.Property(p => p.SystemKey).HasMaxLength(40);
        builder.Property(p => p.Name).HasMaxLength(80).IsRequired();
        builder.Property(p => p.Description).HasMaxLength(300);
        builder.Property(p => p.MatrixJson).IsRequired();
        builder.Property(p => p.LegacyRole).HasMaxLength(64).IsRequired();
        builder.Ignore(p => p.IsLocked);
        builder.HasIndex(p => new { p.TenantId, p.Name }).IsUnique();
    }
}

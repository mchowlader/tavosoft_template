namespace TavoSoft.App.Data.Entities;

public sealed class SiteSetting : IAuditableEntity
{
    public static readonly Guid SingletonId = Guid.Parse("01900000-0000-7000-8000-000000000001");

    public Guid Id { get; set; } = SingletonId;
    public string BusinessName { get; set; } = "TavoSoft";
    public string Tagline { get; set; } = "Custom Web Applications, E-Commerce, and Inventory Automation Software";
    public string WhatsAppNumber { get; set; } = "+880 1710-025023";
    public string SupportEmail { get; set; } = "contact@tavosoft.local";
    public string? Address { get; set; } = "Dhaka, Bangladesh";
    public string? AboutContent { get; set; } = "We build reliable, mobile-first web applications, e-commerce platforms, and inventory automation systems for growing businesses.";
    public string? LogoPath { get; set; }
    public string? CopyrightText { get; set; }
    public bool AllowPublicRegistration { get; set; } = true;

    // Optimistic concurrency token backed by PostgreSQL system column 'xmin'.
    public uint RowVersion { get; set; }

    public Guid? CreatedBy { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public Guid? UpdatedBy { get; set; }
    public DateTimeOffset? UpdatedAtUtc { get; set; }
}

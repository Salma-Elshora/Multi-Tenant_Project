using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Resturanto.Data.Entities;

namespace Resturanto.Data;

/// <summary>
/// The single EF Core context of the project.
/// Inherits from IdentityUserContext so we get the users/claims/logins/tokens
/// tables without Identity roles (roles live on Membership instead).
/// </summary>
public class AppDbContext : IdentityUserContext<ApplicationUser, Guid>
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Restaurant> Restaurants => Set<Restaurant>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<EmployeeBranch> EmployeeBranches => Set<EmployeeBranch>();
    public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<MenuItem> MenuItems => Set<MenuItem>();
    public DbSet<BranchMenuItem> BranchMenuItems => Set<BranchMenuItem>();
    public DbSet<RestaurantTable> RestaurantTables => Set<RestaurantTable>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<RestaurantWebsite> RestaurantWebsites => Set<RestaurantWebsite>();
    public DbSet<RestaurantSetting> RestaurantSettings => Set<RestaurantSetting>();
    public DbSet<Plan> Plans => Set<Plan>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // ---------- Identity user ----------
        builder.Entity<ApplicationUser>(e =>
        {
            e.Property(x => x.FullName).HasMaxLength(150).IsRequired();
            e.HasIndex(x => x.NormalizedEmail)
                .HasDatabaseName("EmailIndex")
                .IsUnique()
                .HasFilter("[NormalizedEmail] IS NOT NULL");
        });

        // ---------- Platform ----------
        builder.Entity<Tenant>(e =>
        {
            e.ToTable("Tenants");
            e.HasKey(x => x.TenantId);
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.Slug).HasMaxLength(60).IsRequired();
            e.HasIndex(x => x.Slug).IsUnique();
            e.Property(x => x.IsActive).HasDefaultValue(true);
        });

        builder.Entity<Restaurant>(e =>
        {
            e.ToTable("Restaurants");
            e.HasKey(x => x.RestaurantId);
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.Description).HasMaxLength(1000);
            e.Property(x => x.Logo).HasMaxLength(300);
            e.Property(x => x.IsActive).HasDefaultValue(true);
            e.HasIndex(x => x.TenantId);
            e.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();

            e.HasOne(x => x.Tenant)
                .WithMany(x => x.Restaurants)
                .HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Branch>(e =>
        {
            e.ToTable("Branches");
            e.HasKey(x => x.BranchId);
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.Address).HasMaxLength(300);
            e.Property(x => x.Phone).HasMaxLength(30);
            e.Property(x => x.IsActive).HasDefaultValue(true);
            e.HasIndex(x => new { x.RestaurantId, x.Name }).IsUnique();

            e.HasOne(x => x.Restaurant)
                .WithMany(x => x.Branches)
                .HasForeignKey(x => x.RestaurantId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Membership>(e =>
        {
            e.ToTable("Memberships");
            e.HasKey(x => x.MembershipId);
            e.Property(x => x.IsActive).HasDefaultValue(true);
            e.HasIndex(x => new { x.UserId, x.TenantId }).IsUnique();
            e.HasIndex(x => x.TenantId);

            e.HasOne(x => x.User)
                .WithMany(x => x.Memberships)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(x => x.Tenant)
                .WithMany(x => x.Memberships)
                .HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<EmployeeBranch>(e =>
        {
            e.ToTable("EmployeeBranches");
            e.HasKey(x => x.EmployeeBranchId);
            e.HasIndex(x => new { x.MembershipId, x.BranchId }).IsUnique();
            e.HasIndex(x => x.BranchId);

            e.HasOne(x => x.Membership)
                .WithMany(x => x.EmployeeBranches)
                .HasForeignKey(x => x.MembershipId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasOne(x => x.Branch)
                .WithMany(x => x.EmployeeBranches)
                .HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ActivityLog>(e =>
        {
            e.ToTable("ActivityLogs");
            e.HasKey(x => x.ActivityLogId);
            e.Property(x => x.Action).HasMaxLength(80).IsRequired();
            e.Property(x => x.EntityType).HasMaxLength(80);
            e.Property(x => x.EntityId).HasMaxLength(80);
            e.Property(x => x.Description).HasMaxLength(500);
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => x.TenantId);

            e.HasOne(x => x.Tenant)
                .WithMany(x => x.ActivityLogs)
                .HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // ---------- Menu ----------
        builder.Entity<Category>(e =>
        {
            e.ToTable("Categories");
            e.HasKey(x => x.CategoryId);
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.IsArchived).HasDefaultValue(false);
            e.HasIndex(x => new { x.RestaurantId, x.Name }).IsUnique();
            e.HasIndex(x => new { x.RestaurantId, x.DisplayOrder });
            e.HasIndex(x => x.TenantId);

            e.HasOne(x => x.Tenant)
                .WithMany(x => x.Categories)
                .HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(x => x.Restaurant)
                .WithMany(x => x.Categories)
                .HasForeignKey(x => x.RestaurantId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<MenuItem>(e =>
        {
            e.ToTable("MenuItems");
            e.HasKey(x => x.MenuItemId);
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.Description).HasMaxLength(1000);
            e.Property(x => x.Image).HasMaxLength(300);
            e.Property(x => x.Price).HasPrecision(18, 2);
            e.Property(x => x.IsAvailable).HasDefaultValue(true);
            e.Property(x => x.IsArchived).HasDefaultValue(false);
            e.HasIndex(x => new { x.CategoryId, x.Name }).IsUnique();
            e.HasIndex(x => new { x.CategoryId, x.DisplayOrder });
            e.ToTable(t => t.HasCheckConstraint("CK_MenuItems_Price", "[Price] >= 0"));

            e.HasOne(x => x.Category)
                .WithMany(x => x.Items)
                .HasForeignKey(x => x.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<BranchMenuItem>(e =>
        {
            e.ToTable("BranchMenuItems");
            e.HasKey(x => x.BranchMenuItemId);
            e.Property(x => x.PriceOverride).HasPrecision(18, 2);
            e.Property(x => x.IsAvailable).HasDefaultValue(true);
            e.HasIndex(x => new { x.BranchId, x.MenuItemId }).IsUnique();
            e.ToTable(t => t.HasCheckConstraint(
                "CK_BranchMenuItems_PriceOverride",
                "[PriceOverride] IS NULL OR [PriceOverride] >= 0"));

            e.HasOne(x => x.Branch)
                .WithMany(x => x.BranchMenuItems)
                .HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasOne(x => x.MenuItem)
                .WithMany(x => x.BranchItems)
                .HasForeignKey(x => x.MenuItemId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // ---------- Sales ----------
        builder.Entity<RestaurantTable>(e =>
        {
            e.ToTable("RestaurantTables");
            e.HasKey(x => x.TableId);
            e.Property(x => x.TableNumber).HasMaxLength(20).IsRequired();
            e.Property(x => x.IsActive).HasDefaultValue(true);
            e.HasIndex(x => new { x.BranchId, x.TableNumber }).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("CK_RestaurantTables_Capacity", "[Capacity] > 0"));

            e.HasOne(x => x.Branch)
                .WithMany(x => x.Tables)
                .HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Customer>(e =>
        {
            e.ToTable("Customers");
            e.HasKey(x => x.CustomerId);
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.Phone).HasMaxLength(30);
            e.Property(x => x.Email).HasMaxLength(150);
            e.HasIndex(x => x.TenantId);
            e.HasIndex(x => new { x.TenantId, x.Phone })
                .IsUnique()
                .HasFilter("[Phone] IS NOT NULL");

            e.HasOne(x => x.Tenant)
                .WithMany(x => x.Customers)
                .HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Order>(e =>
        {
            e.ToTable("Orders");
            e.HasKey(x => x.OrderId);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.Property(x => x.DeliveryAddress).HasMaxLength(300);
            e.Property(x => x.SubTotal).HasPrecision(18, 2);
            e.Property(x => x.DiscountAmount).HasPrecision(18, 2);
            e.Property(x => x.TotalAmount).HasPrecision(18, 2);
            e.HasIndex(x => new { x.BranchId, x.OrderNumber }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.CreatedAt });
            e.HasIndex(x => new { x.BranchId, x.Status });
            e.HasIndex(x => new { x.BranchId, x.CreatedAt });
            e.HasIndex(x => x.TableId);

            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Orders_Discount", "[DiscountAmount] >= 0");
                t.HasCheckConstraint("CK_Orders_Total", "[TotalAmount] = [SubTotal] - [DiscountAmount]");
                t.HasCheckConstraint("CK_Orders_TotalPositive", "[TotalAmount] >= 0");
                t.HasCheckConstraint("CK_Orders_DineInTable",
                    "([OrderType] = 1 AND [TableId] IS NOT NULL) OR ([OrderType] <> 1)");
            });

            e.HasOne(x => x.Tenant)
                .WithMany(x => x.Orders)
                .HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(x => x.Branch)
                .WithMany(x => x.Orders)
                .HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(x => x.Table)
                .WithMany(x => x.Orders)
                .HasForeignKey(x => x.TableId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(x => x.Customer)
                .WithMany(x => x.Orders)
                .HasForeignKey(x => x.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(x => x.CreatedByUser)
                .WithMany()
                .HasForeignKey(x => x.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<OrderItem>(e =>
        {
            e.ToTable("OrderItems");
            e.HasKey(x => x.OrderItemId);
            e.Property(x => x.MenuItemName).HasMaxLength(150).IsRequired();
            e.Property(x => x.Notes).HasMaxLength(300);
            e.Property(x => x.UnitPrice).HasPrecision(18, 2);
            e.Property(x => x.Subtotal).HasPrecision(18, 2);
            e.HasIndex(x => x.OrderId);
            e.HasIndex(x => x.MenuItemId);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_OrderItems_Quantity", "[Quantity] > 0");
                t.HasCheckConstraint("CK_OrderItems_Subtotal", "[Subtotal] = [Quantity] * [UnitPrice]");
            });

            e.HasOne(x => x.Order)
                .WithMany(x => x.Items)
                .HasForeignKey(x => x.OrderId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasOne(x => x.MenuItem)
                .WithMany(x => x.OrderItems)
                .HasForeignKey(x => x.MenuItemId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Payment>(e =>
        {
            e.ToTable("Payments");
            e.HasKey(x => x.PaymentId);
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.Reference).HasMaxLength(100);
            e.HasIndex(x => new { x.OrderId, x.PaymentStatus });
            e.ToTable(t => t.HasCheckConstraint("CK_Payments_Amount", "[Amount] > 0"));

            e.HasOne(x => x.Order)
                .WithMany(x => x.Payments)
                .HasForeignKey(x => x.OrderId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(x => x.CreatedByUser)
                .WithMany()
                .HasForeignKey(x => x.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // ---------- Public website ----------
        builder.Entity<RestaurantWebsite>(e =>
        {
            e.ToTable("RestaurantWebsites");
            e.HasKey(x => x.WebsiteId);
            e.Property(x => x.Slug).HasMaxLength(80).IsRequired();
            e.HasIndex(x => x.Slug).IsUnique();
            e.HasIndex(x => x.RestaurantId).IsUnique();
            e.Property(x => x.IsPublished).HasDefaultValue(false);

            e.HasOne(x => x.Restaurant)
                .WithOne(x => x.Website)
                .HasForeignKey<RestaurantWebsite>(x => x.RestaurantId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<RestaurantSetting>(e =>
        {
            e.ToTable("RestaurantSettings");
            e.HasKey(x => x.SettingId);
            e.Property(x => x.PrimaryColor).HasMaxLength(7).IsRequired();
            e.Property(x => x.SecondaryColor).HasMaxLength(7).IsRequired();
            e.Property(x => x.AboutText).HasMaxLength(2000);
            e.Property(x => x.ContactInfo).HasMaxLength(500);
            e.HasIndex(x => x.RestaurantId).IsUnique();
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_RestaurantSettings_PrimaryColor",
                    "[PrimaryColor] LIKE '#[0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f]'");
                t.HasCheckConstraint("CK_RestaurantSettings_SecondaryColor",
                    "[SecondaryColor] LIKE '#[0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f]'");
            });

            e.HasOne(x => x.Restaurant)
                .WithOne(x => x.Setting)
                .HasForeignKey<RestaurantSetting>(x => x.RestaurantId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // ---------- Billing ----------
        builder.Entity<Plan>(e =>
        {
            e.ToTable("Plans");
            e.HasKey(x => x.PlanId);
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.Price).HasPrecision(18, 2);
            e.Property(x => x.IsActive).HasDefaultValue(true);
            e.HasIndex(x => x.Name).IsUnique();
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Plans_Price", "[Price] >= 0");
                t.HasCheckConstraint("CK_Plans_Limits",
                    "([MaxBranches] IS NULL OR [MaxBranches] > 0) AND ([MaxUsers] IS NULL OR [MaxUsers] > 0)");
            });
        });

        builder.Entity<Subscription>(e =>
        {
            e.ToTable("Subscriptions");
            e.HasKey(x => x.SubscriptionId);
            e.Property(x => x.StartDate).HasColumnType("date");
            e.Property(x => x.EndDate).HasColumnType("date");
            e.Property(x => x.PriceAtPurchase).HasPrecision(18, 2);
            e.HasIndex(x => new { x.TenantId, x.Status });
            // At most one Active subscription per tenant (Status = 1).
            e.HasIndex(x => x.TenantId)
                .IsUnique()
                .HasFilter("[Status] = 1")
                .HasDatabaseName("UX_Subscriptions_TenantId_Active");
            e.ToTable(t => t.HasCheckConstraint("CK_Subscriptions_Dates", "[EndDate] > [StartDate]"));

            e.HasOne(x => x.Tenant)
                .WithMany(x => x.Subscriptions)
                .HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(x => x.Plan)
                .WithMany(x => x.Subscriptions)
                .HasForeignKey(x => x.PlanId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        StampTimestamps();
        return base.SaveChangesAsync(cancellationToken);
    }

    private void StampTimestamps()
    {
        var now = DateTime.UtcNow;

        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State == EntityState.Added && entry.Entity is IHasCreatedAt created)
            {
                if (created.CreatedAt == default)
                {
                    created.CreatedAt = now;
                }
            }

            if (entry.State == EntityState.Modified && entry.Entity is IHasUpdatedAt updated)
            {
                updated.UpdatedAt = now;
            }
        }
    }
}
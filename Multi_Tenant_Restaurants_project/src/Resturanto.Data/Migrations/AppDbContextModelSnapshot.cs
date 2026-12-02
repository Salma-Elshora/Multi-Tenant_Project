using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Resturanto.Data.Entities;

namespace Resturanto.Data.Seed;

/// <summary>
/// Development seed: subscription plans, platform administrator, and idempotent demo restaurant data.
/// </summary>
public static class SeedData
{
    public const string PlatformAdminEmail = "admin@resturanto.app";
    public const string PlatformAdminPassword = "Admin@12345";

    public const string DemoTenantSlug = "demo-bistro";
    public const string DemoOwnerEmail = "owner@demo-bistro.app";
    public const string DemoCashierEmail = "cashier@demo-bistro.app";
    public const string DemoKitchenEmail = "kitchen@demo-bistro.app";
    public const string DemoAccountantEmail = "accountant@demo-bistro.app";
    public const string DemoPassword = "Demo@12345";

    public static async Task InitializeAsync(IServiceProvider services, bool includeDemoData = false)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        await db.Database.MigrateAsync();

        if (!await db.Plans.AnyAsync())
        {
            db.Plans.AddRange(
                new Plan
                {
                    Name = "Starter",
                    Description = "One branch, one menu and a public page.",
                    Price = 0m,
                    BillingPeriod = BillingPeriod.Monthly,
                    MaxBranches = 1,
                    MaxUsers = 5,
                    DisplayOrder = 1
                },
                new Plan
                {
                    Name = "Growth",
                    Description = "Three branches, full reports and branch pricing.",
                    Price = 449m,
                    BillingPeriod = BillingPeriod.Monthly,
                    MaxBranches = 3,
                    MaxUsers = 20,
                    DisplayOrder = 2
                },
                new Plan
                {
                    Name = "Enterprise",
                    Description = "Unlimited branches and users with priority support.",
                    Price = 1199m,
                    BillingPeriod = BillingPeriod.Monthly,
                    MaxBranches = null,
                    MaxUsers = null,
                    DisplayOrder = 3
                });
        }

        if (await users.FindByEmailAsync(PlatformAdminEmail) is null)
        {
            var admin = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = PlatformAdminEmail,
                Email = PlatformAdminEmail,
                FullName = "Platform Admin",
                EmailConfirmed = true,
                IsPlatformAdmin = true
            };

            var result = await users.CreateAsync(admin, PlatformAdminPassword);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    "Could not create the platform admin: " +
                    string.Join("; ", result.Errors.Select(e => e.Description)));
            }
        }

        await db.SaveChangesAsync();

        if (includeDemoData)
        {
            await SeedDemoInternalAsync(db, users);
        }
    }

    public static async Task SeedDemoAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await SeedDemoInternalAsync(db, users);
    }

    private static async Task SeedDemoInternalAsync(AppDbContext db, UserManager<ApplicationUser> users)
    {
        // Demo accounts can already exist without a password (older seeds,
        // Google-only sign-ups, or manual edits). Restore the documented demo
        // credentials before the tenant check so those logins keep working.
        // A user that already has a password is never touched.
        await EnsureDemoPasswordsAsync(users);

        if (await db.Tenants.AnyAsync(t => t.Slug == DemoTenantSlug))
        {
            return;
        }

        var growthPlan = await db.Plans
            .Where(p => p.IsActive)
            .OrderByDescending(p => p.MaxBranches == 3)
            .ThenBy(p => p.DisplayOrder)
            .FirstOrDefaultAsync();

        if (growthPlan is null)
        {
            return;
        }

        var owner = await EnsureUserAsync(users, DemoOwnerEmail, "Tarek Mansour");
        var cashier = await EnsureUserAsync(users, DemoCashierEmail, "Nour El-Din");
        var kitchen = await EnsureUserAsync(users, DemoKitchenEmail, "Hassan Chef");
        var accountant = await EnsureUserAsync(users, DemoAccountantEmail, "Salma Adel");

        var tenant = new Tenant { Name = "Demo Bistro", Slug = DemoTenantSlug, IsActive = true };
        var restaurant = new Restaurant
        {
            Tenant = tenant,
            Name = "Demo Bistro",
            Description = "Charcoal grill, Egyptian classics, and fresh juices.",
            IsActive = true
        };

        var zamalek = new Branch
        {
            Restaurant = restaurant,
            Name = "Zamalek",
            Address = "26th of July Corridor, Zamalek, Cairo",
            Phone = "+20 100 222 3344",
            IsActive = true
        };
        var maadi = new Branch
        {
            Restaurant = restaurant,
            Name = "Maadi",
            Address = "14 Road 9, Maadi, Cairo",
            Phone = "+20 100 555 6677",
            IsActive = true
        };

        var website = new RestaurantWebsite
        {
            Restaurant = restaurant,
            Slug = DemoTenantSlug,
            IsPublished = true
        };
        var setting = new RestaurantSetting
        {
            Restaurant = restaurant,
            PrimaryColor = "#111315",
            SecondaryColor = "#F4F1E8",
            AboutText = "Neighborhood grill serving Cairo since 2021 with dine-in, takeaway, and fast delivery.",
            ContactInfo = "Hotline: 19220 · Daily 12:00 PM – 1:00 AM"
        };

        var today = DateTime.UtcNow.Date;
        var subscription = new Subscription
        {
            Tenant = tenant,
            PlanId = growthPlan.PlanId,
            StartDate = today,
            EndDate = today.AddDays(30),
            Status = SubscriptionStatus.Active,
            PriceAtPurchase = growthPlan.Price
        };

        var ownerMembership = new Membership { UserId = owner.Id, Tenant = tenant, Role = MembershipRole.Owner };
        var cashierMembership = new Membership
        {
            UserId = cashier.Id,
            Tenant = tenant,
            Role = MembershipRole.Cashier,
            EmployeeBranches = [new EmployeeBranch { Branch = zamalek }]
        };
        var kitchenMembership = new Membership
        {
            UserId = kitchen.Id,
            Tenant = tenant,
            Role = MembershipRole.Kitchen,
            EmployeeBranches = [new EmployeeBranch { Branch = zamalek }, new EmployeeBranch { Branch = maadi }]
        };
        var accountantMembership = new Membership
        {
            UserId = accountant.Id,
            Tenant = tenant,
            Role = MembershipRole.Accountant
        };

        var starters = new Category { Tenant = tenant, Restaurant = restaurant, Name = "Starters", DisplayOrder = 1 };
        var grills = new Category { Tenant = tenant, Restaurant = restaurant, Name = "Grills", DisplayOrder = 2 };
        var drinks = new Category { Tenant = tenant, Restaurant = restaurant, Name = "Drinks", DisplayOrder = 3 };

        var tahini = new MenuItem { Category = starters, Name = "Mezze & Tahini", Description = "Fresh pita with sesame tahini and pickles", Price = 55m, DisplayOrder = 1 };
        var sambousek = new MenuItem { Category = starters, Name = "Cheese Sambousek", Description = "Crispy pastries (4 pcs)", Price = 75m, DisplayOrder = 2 };
        var kofta = new MenuItem { Category = grills, Name = "Charcoal Kofta", Description = "Served with rice and grilled vegetables", Price = 185m, DisplayOrder = 1 };
        var shish = new MenuItem { Category = grills, Name = "Shish Tawook", Description = "Marinated chicken skewers with garlic dip", Price = 165m, DisplayOrder = 2 };
        var mintLemon = new MenuItem { Category = drinks, Name = "Mint Lemonade", Description = "Fresh blended lemon with mint", Price = 45m, DisplayOrder = 1 };
        var hibiscus = new MenuItem { Category = drinks, Name = "Iced Karkadeh", Description = "Chilled hibiscus infusion", Price = 35m, DisplayOrder = 2 };

        var maadiOverride = new BranchMenuItem { Branch = maadi, MenuItem = kofta, PriceOverride = 195m, IsAvailable = true };

        var t1 = new RestaurantTable { Branch = zamalek, TableNumber = "T1", Capacity = 4, IsActive = true };
        var t2 = new RestaurantTable { Branch = zamalek, TableNumber = "T2", Capacity = 2, IsActive = true };
        var t3 = new RestaurantTable { Branch = maadi, TableNumber = "M1", Capacity = 6, IsActive = true };

        var customer1 = new Customer { Tenant = tenant, Name = "Mona Youssef", Phone = "01012340001", Email = "mona@example.com" };
        var customer2 = new Customer { Tenant = tenant, Name = "Omar Sherif", Phone = "01012340002" };

        var now = DateTime.UtcNow;
        var order1 = new Order
        {
            Tenant = tenant,
            Branch = zamalek,
            Customer = customer1,
            OrderNumber = 1,
            OrderType = OrderType.Takeaway,
            Status = OrderStatus.Completed,
            SubTotal = 230m,
            DiscountAmount = 0m,
            TotalAmount = 230m,
            CreatedByUserId = cashier.Id,
            Source = OrderSource.Pos,
            CreatedAt = now.AddHours(-2),
            Items =
            [
                new OrderItem { MenuItem = kofta, MenuItemName = kofta.Name, Quantity = 1, UnitPrice = 185m, Subtotal = 185m },
                new OrderItem { MenuItem = mintLemon, MenuItemName = mintLemon.Name, Quantity = 1, UnitPrice = 45m, Subtotal = 45m }
            ],
            Payments =
            [
                new Payment { Amount = 230m, PaymentMethod = PaymentMethod.Card, PaymentStatus = PaymentStatus.Completed, PaidAt = now.AddHours(-2), CreatedByUserId = cashier.Id, CreatedAt = now.AddHours(-2) }
            ]
        };

        var order2 = new Order
        {
            Tenant = tenant,
            Branch = maadi,
            Customer = customer2,
            OrderNumber = 1,
            OrderType = OrderType.Delivery,
            DeliveryAddress = "8 Degla St, Maadi",
            Status = OrderStatus.Completed,
            SubTotal = 270m,
            DiscountAmount = 20m,
            TotalAmount = 250m,
            CreatedByUserId = owner.Id,
            Source = OrderSource.Pos,
            CreatedAt = now.AddHours(-1),
            Items =
            [
                new OrderItem { MenuItem = kofta, MenuItemName = kofta.Name, Quantity = 1, UnitPrice = 195m, Subtotal = 195m },
                new OrderItem { MenuItem = sambousek, MenuItemName = sambousek.Name, Quantity = 1, UnitPrice = 75m, Subtotal = 75m }
            ],
            Payments =
            [
                new Payment { Amount = 250m, PaymentMethod = PaymentMethod.Cash, PaymentStatus = PaymentStatus.Completed, PaidAt = now.AddHours(-1), CreatedByUserId = owner.Id, CreatedAt = now.AddHours(-1) }
            ]
        };

        var order3 = new Order
        {
            Tenant = tenant,
            Branch = zamalek,
            Table = t1,
            Customer = customer1,
            OrderNumber = 2,
            OrderType = OrderType.DineIn,
            Status = OrderStatus.Confirmed,
            SubTotal = 220m,
            DiscountAmount = 0m,
            TotalAmount = 220m,
            Notes = "Medium well",
            CreatedByUserId = cashier.Id,
            Source = OrderSource.Pos,
            CreatedAt = now.AddMinutes(-10),
            Items =
            [
                new OrderItem { MenuItem = shish, MenuItemName = shish.Name, Quantity = 1, UnitPrice = 165m, Subtotal = 165m },
                new OrderItem { MenuItem = tahini, MenuItemName = tahini.Name, Quantity = 1, UnitPrice = 55m, Subtotal = 55m }
            ]
        };

        db.AddRange(
            tenant, restaurant, zamalek, maadi, website, setting, subscription,
            ownerMembership, cashierMembership, kitchenMembership, accountantMembership,
            starters, grills, drinks,
            tahini, sambousek, kofta, shish, mintLemon, hibiscus, maadiOverride,
            t1, t2, t3,
            customer1, customer2,
            order1, order2, order3,
            new ActivityLog
            {
                Tenant = tenant,
                UserId = owner.Id,
                Action = "DemoSeeded",
                EntityType = nameof(Tenant),
                Description = "Demo Bistro workspace initialized with sample branches, menu, customers, and orders",
                CreatedAt = now
            });

        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Gives the documented demo accounts their password when one is missing.
    /// Sign-in attempts against a passwordless account fail, so the account can
    /// also be locked out; clearing that lockout makes the repair immediate.
    /// Existing passwords (including changed ones) are left untouched.
    /// </summary>
    private static async Task EnsureDemoPasswordsAsync(UserManager<ApplicationUser> users)
    {
        var demoEmails = new[]
        {
            DemoOwnerEmail,
            DemoCashierEmail,
            DemoKitchenEmail,
            DemoAccountantEmail
        };

        foreach (var email in demoEmails)
        {
            var user = await users.FindByEmailAsync(email);
            if (user is null || await users.HasPasswordAsync(user))
            {
                continue;
            }

            var add = await users.AddPasswordAsync(user, DemoPassword);
            if (!add.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Could not restore the demo password for {email}: " +
                    string.Join("; ", add.Errors.Select(e => e.Description)));
            }

            await users.ResetAccessFailedCountAsync(user);
            await users.SetLockoutEndDateAsync(user, null);
        }
    }

    private static async Task<ApplicationUser> EnsureUserAsync(
        UserManager<ApplicationUser> users,
        string email,
        string fullName)
    {
        var existing = await users.FindByEmailAsync(email);
        if (existing is not null)
        {
            return existing;
        }

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            FullName = fullName,
            EmailConfirmed = true,
            IsActive = true
        };

        var result = await users.CreateAsync(user, DemoPassword);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not create demo user {email}: " +
                string.Join("; ", result.Errors.Select(e => e.Description)));
        }

        return user;
    }
}


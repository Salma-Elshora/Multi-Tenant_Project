using System.Text;
using Resturanto.Data.Entities;

namespace Resturanto.Web.Utilities;

/// <summary>Presentation helpers for values that are stored in code form.</summary>
public static class DisplayText
{
    /// <summary>"TenantRegistered" becomes "Tenant registered" for the activity feed.</summary>
    public static string Humanize(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length + 8);

        for (var i = 0; i < value.Length; i++)
        {
            var current = value[i];

            if (i > 0 && char.IsUpper(current) && !char.IsUpper(value[i - 1]))
            {
                builder.Append(' ');
                builder.Append(char.ToLowerInvariant(current));
                continue;
            }

            builder.Append(i == 0 ? char.ToUpperInvariant(current) : current);
        }

        return builder.ToString().Replace('_', ' ');
    }

    /// <summary>Status is stored in UTC; show it in the server's local time.</summary>
    public static DateTime Local(DateTime value)
        => DateTime.SpecifyKind(value, DateTimeKind.Utc).ToLocalTime();

    public static string StatusPill(OrderStatus status) => status switch
    {
        OrderStatus.Pending or OrderStatus.Confirmed or OrderStatus.Preparing => "pill--amber",
        OrderStatus.Ready or OrderStatus.Completed => "pill--lime",
        OrderStatus.Cancelled => "pill--coral",
        _ => "pill--plain"
    };

    public static string OrderTypeLabel(OrderType type) => type switch
    {
        OrderType.DineIn => "Dine-in",
        OrderType.Takeaway => "Takeaway",
        OrderType.Delivery => "Delivery",
        _ => type.ToString()
    };
}
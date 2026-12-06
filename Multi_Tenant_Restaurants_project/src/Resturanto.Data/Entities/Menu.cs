namespace Resturanto.Data.Entities;

public enum MembershipRole
{
    Owner = 1,
    Manager = 2,
    Cashier = 3,
    Waiter = 4,
    Kitchen = 5,
    Accountant = 6
}

public enum OrderType
{
    DineIn = 1,
    Takeaway = 2,
    Delivery = 3
}

public enum OrderStatus
{
    Pending = 1,
    Confirmed = 2,
    Preparing = 3,
    Ready = 4,
    Served = 5,
    Completed = 6,
    Cancelled = 7
}

public enum OrderSource
{
    Pos = 1,
    Web = 2
}

public enum PaymentMethod
{
    Cash = 1,
    Card = 2,
    Wallet = 3
}

public enum PaymentStatus
{
    Pending = 1,
    Completed = 2,
    Failed = 3,
    Refunded = 4
}

public enum SubscriptionStatus
{
    Active = 1,
    Pending = 2,
    Expired = 3,
    Cancelled = 4
}

public enum BillingPeriod
{
    Monthly = 1,
    Yearly = 2
}
ٍ
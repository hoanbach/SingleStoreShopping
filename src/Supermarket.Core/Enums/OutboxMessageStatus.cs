namespace Supermarket.Core.Enums;

/// <summary>
/// Trạng thái xử lý của bản ghi trong bảng hạ tầng dbo.OutboxMessages.
/// </summary>
public enum OutboxMessageStatus
{
    Pending = 0,
    Processing = 1,
    Published = 2,
    DeadLetter = 3
}

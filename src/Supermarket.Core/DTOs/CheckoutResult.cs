namespace Supermarket.Core.DTOs;

// Kết quả thao tác ứng dụng; không thêm trạng thái Orders/PaymentStatus trong SQL.
public enum CheckoutOutcome { Succeeded, ReviewRequired, PaymentFailed, Failed, Unknown }

public sealed record CheckoutResult(CheckoutOutcome Outcome, string Message, OrderReceipt? Receipt = null);

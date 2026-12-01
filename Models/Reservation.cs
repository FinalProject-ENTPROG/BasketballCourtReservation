
using System.ComponentModel.DataAnnotations;
using firstASP.Validation;

namespace firstASP.Models;

public class Reservation
{
    public int Id { get; set; }

    [Display(Name = "Customer")]
    public int CustomerId { get; set; }

    public Customer? Customer { get; set; }

    [DataType(DataType.Date)]
    [NotPastDate(ErrorMessage = "Date cannot be in the past.")]
    [Display(Name = "Date")]
    public DateTime ReservationDate { get; set; } = DateTime.Today;

    [Range(6, 21, ErrorMessage = "Start hour must be 6 (6 AM) to 21 (9 PM).")]
    [Display(Name = "Start Hour (24h)")]
    public int StartHour { get; set; }

    [Range(1, 4, ErrorMessage = "Book 1 to 4 hours.")]
    public int Hours { get; set; } = 1;

    [Display(Name = "Price per Hour")]
    public decimal PricePerHour { get; set; } = 300;

    // User account ownership
    public string? UserId { get; set; }

    // Original reservation payment
    [StringLength(30)]
    public string PaymentStatus { get; set; } = "Unpaid";

    [StringLength(100)]
    public string? PaymentReference { get; set; }

    // Actual amount successfully paid
    public decimal? AmountPaid { get; set; }

    // Customer's requested schedule change
    [DataType(DataType.Date)]
    public DateTime? PendingReservationDate { get; set; }

    [Range(6, 21)]
    public int? PendingStartHour { get; set; }

    [Range(1, 4)]
    public int? PendingHours { get; set; }

    // Additional payment or refund for an edit
    public decimal? PendingPaymentAmount { get; set; }

    public decimal? PendingRefundAmount { get; set; }

    [StringLength(100)]
    public string? PendingPaymentReference { get; set; }

    // None, Pending, AwaitingPayment, AwaitingRefund,
    // Approved, or Rejected
    [StringLength(20)]
    public string EditRequestStatus { get; set; } = "None";
}

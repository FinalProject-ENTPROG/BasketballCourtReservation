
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

    // Payment information
    [StringLength(30)]
    public string PaymentStatus { get; set; } = "Unpaid";

    [StringLength(100)]
    public string? PaymentReference { get; set; }
}

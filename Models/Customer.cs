using System.ComponentModel.DataAnnotations;
namespace firstASP.Models;

public class Customer
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Please enter a name.")]
    [StringLength(100, MinimumLength = 2)]
    [Display(Name = "Full Name")]
    public string Name { get; set; } = "";

    [EmailAddress]
    public string? Email { get; set; }

    [Required(ErrorMessage = "Please enter a phone number.")]
    [Phone]
    public string Phone { get; set; } = "";
}

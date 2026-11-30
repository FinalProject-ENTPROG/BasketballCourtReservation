using System.ComponentModel.DataAnnotations;
namespace firstASP.Validation;

public class NotPastDateAttribute : ValidationAttribute
{
    protected override ValidationResult? IsValid(object? value, ValidationContext ctx)
    {
        if (value is DateTime d && d.Date < DateTime.Today)
            return new ValidationResult(ErrorMessage ?? "Date cannot be in the past.");
        return ValidationResult.Success;
    }
}

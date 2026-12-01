using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using firstASP.Data;
using firstASP.Models;
using firstASP.Services;

namespace firstASP.Controllers
{
    [Authorize]
    public class ReservationsController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly MayaCheckoutService _mayaService;

        private const decimal HourlyRate = 300;

        private const string PublicBaseUrl =
            "https://shiny-guacamole-g47pqwpvrv66h9jxr-5292.app.github.dev";

        public ReservationsController(
            ApplicationDbContext context,
            MayaCheckoutService mayaService)
        {
            _context = context;
            _mayaService = mayaService;
        }

        private string CurrentUserId =>
            User.FindFirstValue(ClaimTypes.NameIdentifier)!;

        private bool IsAdmin => User.IsInRole("Admin");

        // List reservations
        public async Task<IActionResult> Index(string searchString)
        {
            var items = _context.Reservation
                .Include(r => r.Customer)
                .AsQueryable();

            if (!IsAdmin)
                items = items.Where(r => r.UserId == CurrentUserId);

            if (!string.IsNullOrWhiteSpace(searchString) && IsAdmin)
                items = items.Where(r =>
                    r.Customer!.Name.Contains(searchString));

            ViewData["searchString"] = searchString;

            return View(await items
                .OrderBy(r => r.ReservationDate)
                .ThenBy(r => r.StartHour)
                .ToListAsync());
        }

        // Reservation details
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
                return NotFound();

            var reservation = await _context.Reservation
                .Include(r => r.Customer)
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reservation == null)
                return NotFound();

            if (!IsAdmin && reservation.UserId != CurrentUserId)
                return Forbid();

            return View(reservation);
        }

        // Display reservation form
        public IActionResult Create()
        {
            if (IsAdmin)
            {
                ViewData["CustomerId"] =
                    new SelectList(_context.Customer, "Id", "Name");
            }

            return View();
        }

        // Get available starting hours
        [HttpGet]
        public async Task<IActionResult> GetAvailableStartHours(
            DateTime date,
            int hours = 1)
        {
            if (hours < 1 || hours > 4)
                return BadRequest("Select between 1 and 4 hours.");

            if (date.Date < DateTime.Today)
                return Json(new int[0]);

            var bookedReservations = await _context.Reservation
                .Where(r => r.ReservationDate.Date == date.Date)
                .Select(r => new { r.StartHour, r.Hours })
                .ToListAsync();

            var availableHours = Enumerable
                .Range(6, 17 - hours)
                .Where(startHour =>
                    !bookedReservations.Any(r =>
                        startHour < r.StartHour + r.Hours &&
                        r.StartHour < startHour + hours))
                .ToList();

            return Json(availableHours);
        }

        // Create reservation and start Maya checkout
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            [Bind("CustomerId,ReservationDate,StartHour,Hours")]
            Reservation reservation)
        {
            reservation.PricePerHour = HourlyRate;

            if (IsAdmin)
            {
                bool customerExists = await _context.Customer
                    .AnyAsync(c => c.Id == reservation.CustomerId);

                if (!customerExists)
                {
                    ModelState.AddModelError(
                        "CustomerId",
                        "Please select a valid customer.");
                }
            }
            else
            {
                var email = User.Identity?.Name;

                var customer = await _context.Customer
                    .FirstOrDefaultAsync(c => c.Email == email);

                if (customer == null)
                    return BadRequest("Customer profile not found.");

                reservation.CustomerId = customer.Id;
                reservation.UserId = CurrentUserId;
            }

            CheckBooking(reservation);

            if (!ModelState.IsValid)
            {
                if (IsAdmin)
                {
                    ViewData["CustomerId"] =
                        new SelectList(
                            _context.Customer,
                            "Id",
                            "Name",
                            reservation.CustomerId);
                }

                return View(reservation);
            }

            reservation.PaymentStatus = "Unpaid";
            reservation.AmountPaid = null;

            _context.Reservation.Add(reservation);
            await _context.SaveChangesAsync();

            if (IsAdmin)
                return RedirectToAction(nameof(Index));

            try
            {
                decimal totalAmount =
                    reservation.PricePerHour * reservation.Hours;

                string referenceNumber =
                    "RES-" + reservation.Id + "-" +
                    Guid.NewGuid().ToString("N").Substring(0, 12);

                var checkout = await _mayaService.CreateCheckoutAsync(
                    totalAmount,
                    referenceNumber,
                    "Basketball Court Reservation #" + reservation.Id,
                    $"{PublicBaseUrl}/Reservations/PaymentSuccess?id={reservation.Id}",
                    $"{PublicBaseUrl}/Reservations/PaymentFailed?id={reservation.Id}",
                    $"{PublicBaseUrl}/Reservations/PaymentCancelled?id={reservation.Id}");

                reservation.PaymentReference = checkout.CheckoutId;
                await _context.SaveChangesAsync();

                return Redirect(checkout.RedirectUrl);
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.ToString());

                TempData["PaymentMessage"] =
                    "Maya Error: " + ex.Message;

                return RedirectToAction(
                    nameof(Details),
                    new { id = reservation.Id });
            }
        }

        // Start original Maya checkout again
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Pay(int id)
        {
            var reservation = await _context.Reservation
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reservation == null)
                return NotFound();

            if (IsAdmin || reservation.UserId != CurrentUserId)
                return Forbid();

            if (reservation.PaymentStatus == "Paid")
            {
                TempData["PaymentMessage"] =
                    "This reservation has already been paid.";

                return RedirectToAction(nameof(Details), new { id });
            }

            if (reservation.EditRequestStatus == "AwaitingPayment" ||
                reservation.EditRequestStatus == "AwaitingRefund")
            {
                TempData["PaymentMessage"] =
                    "Please complete your pending schedule adjustment first.";

                return RedirectToAction(nameof(Details), new { id });
            }

            try
            {
                decimal totalAmount =
                    reservation.PricePerHour * reservation.Hours;

                string referenceNumber =
                    "RES-" + reservation.Id + "-" +
                    Guid.NewGuid().ToString("N").Substring(0, 12);

                var checkout = await _mayaService.CreateCheckoutAsync(
                    totalAmount,
                    referenceNumber,
                    "Basketball Court Reservation #" + id,
                    $"{PublicBaseUrl}/Reservations/PaymentSuccess?id={id}",
                    $"{PublicBaseUrl}/Reservations/PaymentFailed?id={id}",
                    $"{PublicBaseUrl}/Reservations/PaymentCancelled?id={id}");

                reservation.PaymentReference = checkout.CheckoutId;
                await _context.SaveChangesAsync();

                return Redirect(checkout.RedirectUrl);
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.ToString());

                TempData["PaymentMessage"] =
                    "Maya Error: " + ex.Message;

                return RedirectToAction(nameof(Details), new { id });
            }
        }

        // Verify original payment after Maya redirects back
        [HttpGet]
        public async Task<IActionResult> PaymentSuccess(int id)
        {
            var reservation = await _context.Reservation
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reservation == null)
                return NotFound();

            if (!IsAdmin && reservation.UserId != CurrentUserId)
                return Forbid();

            if (string.IsNullOrWhiteSpace(reservation.PaymentReference))
            {
                TempData["PaymentMessage"] =
                    "No Maya payment reference was found.";

                return RedirectToAction(nameof(Details), new { id });
            }

            try
            {
                string status =
                    await _mayaService.GetPaymentStatusAsync(
                        reservation.PaymentReference);

                if (status == "PAYMENT_SUCCESS")
                {
                    reservation.PaymentStatus = "Paid";

                    if (reservation.AmountPaid == null)
                    {
                        reservation.AmountPaid =
                            reservation.PricePerHour * reservation.Hours;
                    }

                    await _context.SaveChangesAsync();

                    TempData["PaymentMessage"] =
                        "Payment successfully verified by Maya!";
                }
                else
                {
                    TempData["PaymentMessage"] =
                        "Payment is not yet confirmed. Current status: " +
                        status;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.ToString());

                TempData["PaymentMessage"] =
                    "Payment verification error: " + ex.Message;
            }

            return RedirectToAction(nameof(Details), new { id });
        }

        // Maya payment failed
        [HttpGet]
        public IActionResult PaymentFailed(int id)
        {
            TempData["PaymentMessage"] =
                "Payment was unsuccessful. Your reservation remains unpaid.";

            return RedirectToAction(nameof(Details), new { id });
        }

        // Maya payment cancelled
        [HttpGet]
        public IActionResult PaymentCancelled(int id)
        {
            TempData["PaymentMessage"] =
                "Payment was cancelled. Your reservation remains unpaid.";

            return RedirectToAction(nameof(Details), new { id });
        }

        // Admin: view pending edit requests
   [Authorize(Roles = "Admin")]
public async Task<IActionResult> PendingEditRequests()
{
    var requests = await _context.Reservation
        .Include(r => r.Customer)
        .Where(r =>
            r.EditRequestStatus == "Pending" ||
            r.EditRequestStatus == "AwaitingRefund")
        .OrderBy(r => r.ReservationDate)
        .ToListAsync();

    return View(requests);
}

        // Customer: display edit request form
        public async Task<IActionResult> RequestEdit(int? id)
        {
            if (id == null)
                return NotFound();

            var reservation = await _context.Reservation
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reservation == null)
                return NotFound();

            if (IsAdmin || reservation.UserId != CurrentUserId)
                return Forbid();

            if (reservation.EditRequestStatus != "None" &&
                reservation.EditRequestStatus != "Approved" &&
                reservation.EditRequestStatus != "Rejected")
            {
                TempData["Message"] =
                    "You already have an edit request being processed.";

                return RedirectToAction(nameof(Details), new { id });
            }

            return View(reservation);
        }

        // Customer: submit schedule change request
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RequestEdit(
            int id,
            DateTime reservationDate,
            int startHour,
            int hours)
        {
            var old = await _context.Reservation
                .FirstOrDefaultAsync(r => r.Id == id);

            if (old == null)
                return NotFound();

            if (IsAdmin || old.UserId != CurrentUserId)
                return Forbid();

            if (old.EditRequestStatus != "None" &&
                old.EditRequestStatus != "Approved" &&
                old.EditRequestStatus != "Rejected")
            {
                TempData["Message"] =
                    "You already have an edit request being processed.";

                return RedirectToAction(nameof(Details), new { id });
            }

            var requested = new Reservation
            {
                Id = old.Id,
                ReservationDate = reservationDate,
                StartHour = startHour,
                Hours = hours
            };

            CheckBooking(requested);

            if (!ModelState.IsValid)
            {
                TempData["Message"] =
                    "Invalid or unavailable schedule. Please try again.";

                return RedirectToAction(nameof(RequestEdit), new { id });
            }

            old.PendingReservationDate = reservationDate;
            old.PendingStartHour = startHour;
            old.PendingHours = hours;
            old.PendingPaymentAmount = null;
            old.PendingRefundAmount = null;
            old.PendingPaymentReference = null;
            old.EditRequestStatus = "Pending";

            await _context.SaveChangesAsync();

            TempData["Message"] =
                "Your edit request was sent to the admin for approval.";

            return RedirectToAction(nameof(Details), new { id });
        }

        // Admin: approve a customer's edit request
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> ApproveEdit(int id)
        {
            var reservation = await _context.Reservation
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reservation == null)
                return NotFound();

            if (reservation.EditRequestStatus != "Pending" ||
                reservation.PendingReservationDate == null ||
                reservation.PendingStartHour == null ||
                reservation.PendingHours == null)
            {
                TempData["Message"] =
                    "No pending edit request was found.";

                return RedirectToAction(nameof(Index));
            }

            var requested = new Reservation
            {
                Id = reservation.Id,
                ReservationDate =
                    reservation.PendingReservationDate.Value,
                StartHour = reservation.PendingStartHour.Value,
                Hours = reservation.PendingHours.Value
            };

            CheckBooking(requested);

            if (!ModelState.IsValid)
            {
                TempData["Message"] =
                    "The requested schedule is no longer available.";

                return RedirectToAction(nameof(Index));
            }

            decimal oldTotal =
                reservation.PricePerHour * reservation.Hours;

            decimal newTotal =
                reservation.PricePerHour * requested.Hours;

            if (reservation.PaymentStatus != "Paid")
            {
                ApplyPendingSchedule(reservation);

                reservation.PaymentReference = null;
                reservation.AmountPaid = null;
                reservation.EditRequestStatus = "Approved";

                await _context.SaveChangesAsync();

                TempData["Message"] =
                    "Edit approved. The customer must pay the updated reservation.";

                return RedirectToAction(nameof(Index));
            }

            decimal amountAlreadyPaid =
                reservation.AmountPaid ?? oldTotal;

            if (newTotal > amountAlreadyPaid)
            {
                reservation.PendingPaymentAmount =
                    newTotal - amountAlreadyPaid;

                reservation.PendingRefundAmount = null;
                reservation.PendingPaymentReference = null;
                reservation.EditRequestStatus = "AwaitingPayment";

                await _context.SaveChangesAsync();

                TempData["Message"] =
                    "Edit approved, but the customer must pay the additional amount before the schedule changes.";

                return RedirectToAction(nameof(Index));
            }

            if (newTotal < amountAlreadyPaid)
            {
                reservation.PendingRefundAmount =
                    amountAlreadyPaid - newTotal;

                reservation.PendingPaymentAmount = null;
                reservation.EditRequestStatus = "AwaitingRefund";

                await _context.SaveChangesAsync();

                TempData["Message"] =
                    "Edit approved pending refund. The original schedule remains unchanged until the refund is processed.";

                return RedirectToAction(nameof(Index));
            }

            ApplyPendingSchedule(reservation);

            reservation.AmountPaid = amountAlreadyPaid;
            reservation.EditRequestStatus = "Approved";

            await _context.SaveChangesAsync();

            TempData["Message"] =
                "The customer's edit request was approved.";

            return RedirectToAction(nameof(Index));
        }

        // Customer: pay the additional amount for an approved edit
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PayEditAdjustment(int id)
        {
            var reservation = await _context.Reservation
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reservation == null)
                return NotFound();

            if (IsAdmin || reservation.UserId != CurrentUserId)
                return Forbid();

            if (reservation.EditRequestStatus != "AwaitingPayment" ||
                reservation.PendingPaymentAmount == null ||
                reservation.PendingPaymentAmount <= 0)
            {
                TempData["PaymentMessage"] =
                    "There is no additional payment waiting.";

                return RedirectToAction(nameof(Details), new { id });
            }

            try
            {
                string referenceNumber =
                    "ADJ-" + reservation.Id + "-" +
                    Guid.NewGuid().ToString("N").Substring(0, 8);

                var checkout = await _mayaService.CreateCheckoutAsync(
                    reservation.PendingPaymentAmount.Value,
                    referenceNumber,
                    "Additional Court Reservation Payment #" + id,
                    $"{PublicBaseUrl}/Reservations/PaymentAdjustmentSuccess?id={id}",
                    $"{PublicBaseUrl}/Reservations/PaymentFailed?id={id}",
                    $"{PublicBaseUrl}/Reservations/PaymentCancelled?id={id}");

                reservation.PendingPaymentReference = checkout.CheckoutId;

                await _context.SaveChangesAsync();

                return Redirect(checkout.RedirectUrl);
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.ToString());

                TempData["PaymentMessage"] =
                    "Unable to start the additional Maya payment: " +
                    ex.Message;

                return RedirectToAction(nameof(Details), new { id });
            }
        }

        // Verify additional payment and apply the new schedule
        [HttpGet]
        public async Task<IActionResult> PaymentAdjustmentSuccess(int id)
        {
            var reservation = await _context.Reservation
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reservation == null)
                return NotFound();

            if (!IsAdmin && reservation.UserId != CurrentUserId)
                return Forbid();

            if (reservation.EditRequestStatus != "AwaitingPayment" ||
                string.IsNullOrWhiteSpace(
                    reservation.PendingPaymentReference) ||
                reservation.PendingPaymentAmount == null)
            {
                TempData["PaymentMessage"] =
                    "No additional payment is waiting for verification.";

                return RedirectToAction(nameof(Details), new { id });
            }

            try
            {
                string status =
                    await _mayaService.GetPaymentStatusAsync(
                        reservation.PendingPaymentReference);

                if (status == "PAYMENT_SUCCESS")
                {
                    var requested = new Reservation
                    {
                        Id = reservation.Id,
                        ReservationDate =
                            reservation.PendingReservationDate!.Value,
                        StartHour =
                            reservation.PendingStartHour!.Value,
                        Hours =
                            reservation.PendingHours!.Value
                    };

                    CheckBooking(requested);

                    if (!ModelState.IsValid)
                    {
                        TempData["PaymentMessage"] =
                            "Payment was received, but the requested schedule is no longer available. Please contact the admin.";

                        return RedirectToAction(nameof(Details), new { id });
                    }

                    reservation.AmountPaid =
                        (reservation.AmountPaid ??
                         (reservation.PricePerHour * reservation.Hours))
                        + reservation.PendingPaymentAmount.Value;

                    ApplyPendingSchedule(reservation);

                    reservation.EditRequestStatus = "Approved";

                    await _context.SaveChangesAsync();

                    TempData["PaymentMessage"] =
                        "Additional payment verified! Your updated schedule is now confirmed.";
                }
                else
                {
                    TempData["PaymentMessage"] =
                        "Additional payment is not yet confirmed. Maya status: " +
                        status;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.ToString());

                TempData["PaymentMessage"] =
                    "Additional payment verification error: " +
                    ex.Message;
            }

            return RedirectToAction(nameof(Details), new { id });
        }

        // Admin: reject a customer's edit request
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> RejectEdit(int id)
        {
            var reservation = await _context.Reservation
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reservation == null)
                return NotFound();

            if (reservation.EditRequestStatus != "Pending")
            {
                TempData["Message"] =
                    "No pending edit request was found.";

                return RedirectToAction(nameof(Index));
            }

            ClearEditRequest(reservation);
            reservation.EditRequestStatus = "Rejected";

            await _context.SaveChangesAsync();

            TempData["Message"] =
                "The customer's edit request was rejected.";

            return RedirectToAction(nameof(Index));
        }

        // Admin: confirm a manual refund after verifying it was processed
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> CompleteManualRefund(int id)
        {
            var reservation = await _context.Reservation
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reservation == null)
                return NotFound();

            if (reservation.EditRequestStatus != "AwaitingRefund" ||
                reservation.PendingRefundAmount == null ||
                reservation.PendingReservationDate == null ||
                reservation.PendingStartHour == null ||
                reservation.PendingHours == null)
            {
                TempData["Message"] =
                    "No pending refund was found.";

                return RedirectToAction(nameof(Index));
            }

            // Check that the requested schedule is still available
            var requested = new Reservation
            {
                Id = reservation.Id,
                ReservationDate =
                    reservation.PendingReservationDate.Value,
                StartHour = reservation.PendingStartHour.Value,
                Hours = reservation.PendingHours.Value
            };

            CheckBooking(requested);

            if (!ModelState.IsValid)
            {
                TempData["Message"] =
                    "The requested schedule is no longer available. Refund confirmation was not recorded.";

                return RedirectToAction(nameof(Index));
            }

            // Record the amount remaining paid after the refund
            decimal newTotal =
                reservation.PricePerHour * requested.Hours;

            reservation.AmountPaid = newTotal;

            // Apply the new schedule only after admin confirmation
            ApplyPendingSchedule(reservation);

            reservation.EditRequestStatus = "Approved";

            await _context.SaveChangesAsync();

            TempData["Message"] =
                "Manual refund confirmed. The updated reservation schedule is now active.";

            return RedirectToAction(nameof(Index));
        }

        // Apply the requested schedule
        private void ApplyPendingSchedule(Reservation reservation)
        {
            reservation.ReservationDate =
                reservation.PendingReservationDate!.Value;

            reservation.StartHour =
                reservation.PendingStartHour!.Value;

            reservation.Hours =
                reservation.PendingHours!.Value;

            ClearEditRequest(reservation);
        }

        // Clear requested schedule and adjustment information
        private void ClearEditRequest(Reservation reservation)
        {
            reservation.PendingReservationDate = null;
            reservation.PendingStartHour = null;
            reservation.PendingHours = null;
            reservation.PendingPaymentAmount = null;
            reservation.PendingRefundAmount = null;
            reservation.PendingPaymentReference = null;
        }

        // Admin edit
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null)
                return NotFound();

            var reservation =
                await _context.Reservation.FindAsync(id);

            if (reservation == null)
                return NotFound();

            ViewData["CustomerId"] =
                new SelectList(
                    _context.Customer,
                    "Id",
                    "Name",
                    reservation.CustomerId);

            return View(reservation);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Edit(
            int id,
            [Bind("Id,CustomerId,ReservationDate,StartHour,Hours")]
            Reservation reservation)
        {
            if (id != reservation.Id)
                return NotFound();

            var old = await _context.Reservation
                .FirstOrDefaultAsync(r => r.Id == id);

            if (old == null)
                return NotFound();

            reservation.PricePerHour = old.PricePerHour;

            CheckBooking(reservation);

            if (ModelState.IsValid)
            {
                old.CustomerId = reservation.CustomerId;
                old.ReservationDate = reservation.ReservationDate;
                old.StartHour = reservation.StartHour;
                old.Hours = reservation.Hours;

                await _context.SaveChangesAsync();

                return RedirectToAction(nameof(Index));
            }

            ViewData["CustomerId"] =
                new SelectList(
                    _context.Customer,
                    "Id",
                    "Name",
                    reservation.CustomerId);

            return View(reservation);
        }

        // Display delete confirmation
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
                return NotFound();

            var reservation = await _context.Reservation
                .Include(r => r.Customer)
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reservation == null)
                return NotFound();

            if (!IsAdmin)
            {
                if (reservation.UserId != CurrentUserId)
                    return Forbid();

                if (reservation.PaymentStatus == "Paid")
                {
                    TempData["Message"] =
                        "Only unpaid reservations can be deleted.";

                    return RedirectToAction(nameof(Details), new { id });
                }
            }

            return View(reservation);
        }

        // Delete reservation
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var reservation =
                await _context.Reservation.FindAsync(id);

            if (reservation == null)
                return NotFound();

            if (!IsAdmin)
            {
                if (reservation.UserId != CurrentUserId)
                    return Forbid();

                if (reservation.PaymentStatus == "Paid")
                    return Forbid();
            }

            _context.Reservation.Remove(reservation);
            await _context.SaveChangesAsync();

            TempData["Message"] =
                "Reservation successfully deleted.";

            return RedirectToAction(nameof(Index));
        }

        // Validate reservation schedule
        private void CheckBooking(Reservation reservation)
        {
            if (reservation.Hours < 1 || reservation.Hours > 4)
            {
                ModelState.AddModelError(
                    "Hours",
                    "Reservations must be between 1 and 4 hours.");
            }

            if (reservation.StartHour < 6 ||
                reservation.StartHour > 21)
            {
                ModelState.AddModelError(
                    "StartHour",
                    "Please select a valid starting hour.");
            }

            if (reservation.StartHour + reservation.Hours > 22)
            {
                ModelState.AddModelError(
                    "Hours",
                    "The court closes at 10 PM.");
            }

            if (reservation.ReservationDate.Date < DateTime.Today)
            {
                ModelState.AddModelError(
                    "ReservationDate",
                    "You cannot reserve a past date.");
            }

            bool overlap = _context.Reservation.Any(r =>
                r.Id != reservation.Id &&
                r.ReservationDate.Date ==
                    reservation.ReservationDate.Date &&
                r.StartHour <
                    reservation.StartHour + reservation.Hours &&
                reservation.StartHour <
                    r.StartHour + r.Hours);

            if (overlap)
            {
                ModelState.AddModelError(
                    "StartHour",
                    "That time is already reserved.");
            }
        }
    }
}

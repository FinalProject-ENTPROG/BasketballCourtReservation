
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

        // GitHub Codespaces public application address
        private const string PublicBaseUrl =
            "https://cautious-system-97jx94xg5r643pvpx-5292.app.github.dev";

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
            {
                items = items.Where(r => r.UserId == CurrentUserId);
            }

            if (!string.IsNullOrWhiteSpace(searchString) && IsAdmin)
            {
                items = items.Where(r =>
                    r.Customer!.Name.Contains(searchString));
            }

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

        // Get available starting hours for the selected date and duration
        [HttpGet]
        public async Task<IActionResult> GetAvailableStartHours(
            DateTime date,
            int hours = 1)
        {
            if (hours < 1 || hours > 4)
            {
                return BadRequest("Select between 1 and 4 hours.");
            }

            if (date.Date < DateTime.Today)
            {
                return Json(new int[0]);
            }

            var bookedReservations = await _context.Reservation
                .Where(r => r.ReservationDate.Date == date.Date)
                .Select(r => new
                {
                    r.StartHour,
                    r.Hours
                })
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

        // Create reservation and immediately start Maya checkout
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
                {
                    return BadRequest("Customer profile not found.");
                }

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

            // Save as unpaid until payment is verified.
            reservation.PaymentStatus = "Unpaid";

            _context.Reservation.Add(reservation);
            await _context.SaveChangesAsync();

            // Admin can create reservations without customer checkout.
            if (IsAdmin)
            {
                return RedirectToAction(nameof(Index));
            }

            try
            {
                decimal totalAmount =
                    reservation.PricePerHour * reservation.Hours;

                // Maya reference number: maximum 36 characters.
                string referenceNumber =
                    "RES-" + reservation.Id + "-" +
                    Guid.NewGuid().ToString("N").Substring(0, 12);

                string successUrl =
                    $"{PublicBaseUrl}/Reservations/PaymentSuccess?id={reservation.Id}";

                string failureUrl =
                    $"{PublicBaseUrl}/Reservations/PaymentFailed?id={reservation.Id}";

                string cancelUrl =
                    $"{PublicBaseUrl}/Reservations/PaymentCancelled?id={reservation.Id}";

                var checkout =
                    await _mayaService.CreateCheckoutAsync(
                        totalAmount,
                        referenceNumber,
                        "Basketball Court Reservation #" +
                        reservation.Id,
                        successUrl,
                        failureUrl,
                        cancelUrl);

                reservation.PaymentReference = checkout.CheckoutId;

                await _context.SaveChangesAsync();

                // Redirect customer to Maya checkout.
                return Redirect(checkout.RedirectUrl);
            }
            catch (Exception ex)
            {
                Console.WriteLine("MAYA PAYMENT ERROR:");
                Console.WriteLine(ex.ToString());

                TempData["PaymentMessage"] =
                    "Maya Error: " + ex.Message;

                return RedirectToAction(
                    nameof(Details),
                    new { id = reservation.Id });
            }
        }

        // Start Maya checkout again for an unpaid reservation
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

            try
            {
                decimal totalAmount =
                    reservation.PricePerHour * reservation.Hours;

                // Maya reference number: maximum 36 characters.
                string referenceNumber =
                    "RES-" + reservation.Id + "-" +
                    Guid.NewGuid().ToString("N").Substring(0, 12);

                // Use the public Codespaces HTTPS address.
                string successUrl =
                    $"{PublicBaseUrl}/Reservations/PaymentSuccess?id={id}";

                string failureUrl =
                    $"{PublicBaseUrl}/Reservations/PaymentFailed?id={id}";

                string cancelUrl =
                    $"{PublicBaseUrl}/Reservations/PaymentCancelled?id={id}";

                var checkout =
                    await _mayaService.CreateCheckoutAsync(
                        totalAmount,
                        referenceNumber,
                        "Basketball Court Reservation #" + id,
                        successUrl,
                        failureUrl,
                        cancelUrl);

                reservation.PaymentReference = checkout.CheckoutId;

                await _context.SaveChangesAsync();

                return Redirect(checkout.RedirectUrl);
            }
            catch (Exception ex)
            {
                Console.WriteLine("MAYA PAYMENT ERROR:");
                Console.WriteLine(ex.ToString());

                TempData["PaymentMessage"] =
                    "Maya Error: " + ex.Message;

                return RedirectToAction(nameof(Details), new { id });
            }
        }

        // Verify payment after Maya redirects back
        [HttpGet]
        public async Task<IActionResult> PaymentSuccess(int id)
        {
            var reservation = await _context.Reservation
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reservation == null)
                return NotFound();

            if (!IsAdmin && reservation.UserId != CurrentUserId)
                return Forbid();

            if (string.IsNullOrWhiteSpace(
                reservation.PaymentReference))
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
                Console.WriteLine("MAYA VERIFICATION ERROR:");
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

        // Admin delete
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
                return NotFound();

            var reservation = await _context.Reservation
                .Include(r => r.Customer)
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reservation == null)
                return NotFound();

            return View(reservation);
        }

        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var reservation =
                await _context.Reservation.FindAsync(id);

            if (reservation != null)
            {
                _context.Reservation.Remove(reservation);
                await _context.SaveChangesAsync();
            }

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

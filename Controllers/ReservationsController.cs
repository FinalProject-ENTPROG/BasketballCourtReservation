
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using firstASP.Data;
using firstASP.Models;

namespace firstASP.Controllers
{
    public class ReservationsController : Controller
    {
        private readonly ApplicationDbContext _context;
        private const decimal HourlyRate = 300;

        public ReservationsController(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index(string searchString)
        {
            var items = _context.Reservation
                .Include(r => r.Customer)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(searchString))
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

        public async Task<IActionResult> Details(int? id)
        {
            if (id == null) return NotFound();

            var reservation = await _context.Reservation
                .Include(r => r.Customer)
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reservation == null) return NotFound();

            return View(reservation);
        }

        public IActionResult Create()
        {
            ViewData["CustomerId"] =
                new SelectList(_context.Customer, "Id", "Name");

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            [Bind("CustomerId,ReservationDate,StartHour,Hours")]
            Reservation reservation)
        {
            reservation.PricePerHour = HourlyRate;

            CheckBooking(reservation);

            if (ModelState.IsValid)
            {
                _context.Add(reservation);
                await _context.SaveChangesAsync();

                return RedirectToAction(nameof(Index));
            }

            ViewData["CustomerId"] =
                new SelectList(_context.Customer, "Id", "Name",
                reservation.CustomerId);

            return View(reservation);
        }

        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null) return NotFound();

            var reservation = await _context.Reservation.FindAsync(id);

            if (reservation == null) return NotFound();

            ViewData["CustomerId"] =
                new SelectList(_context.Customer, "Id", "Name",
                reservation.CustomerId);

            return View(reservation);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(
            int id,
            [Bind("Id,CustomerId,ReservationDate,StartHour,Hours")]
            Reservation reservation)
        {
            if (id != reservation.Id) return NotFound();

            var old = await _context.Reservation
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == id);

            if (old == null) return NotFound();

            reservation.PricePerHour = old.PricePerHour;

            CheckBooking(reservation);

            if (ModelState.IsValid)
            {
                _context.Update(reservation);
                await _context.SaveChangesAsync();

                return RedirectToAction(nameof(Index));
            }

            ViewData["CustomerId"] =
                new SelectList(_context.Customer, "Id", "Name",
                reservation.CustomerId);

            return View(reservation);
        }

        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null) return NotFound();

            var reservation = await _context.Reservation
                .Include(r => r.Customer)
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reservation == null) return NotFound();

            return View(reservation);
        }

        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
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

        private void CheckBooking(Reservation reservation)
        {
            if (reservation.StartHour + reservation.Hours > 22)
            {
                ModelState.AddModelError(
                    "Hours", "The court closes at 10 PM.");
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
                    "StartHour", "That time is already reserved.");
            }
        }
    }
}

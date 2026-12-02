using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Sentinel.Data;
using Sentinel.Models.Lookups;

namespace Sentinel.Pages.Settings.CaseStatuses
{
    [Authorize(Policy = "Permission.Settings.ManageSystemLookups")]
    public class DeleteModel : PageModel
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<DeleteModel> _logger;

        public DeleteModel(ApplicationDbContext context, ILogger<DeleteModel> logger)
        {
            _context = context;
            _logger = logger;
        }

        [BindProperty]
        public CaseStatus CaseStatus { get; set; } = default!;

        public async Task<IActionResult> OnGetAsync(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var caseStatus = await _context.CaseStatuses.FirstOrDefaultAsync(m => m.Id == id);

            if (caseStatus == null)
            {
                return NotFound();
            }

            CaseStatus = caseStatus;
            return Page();
        }

        public async Task<IActionResult> OnPostAsync(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var caseStatus = await _context.CaseStatuses.FindAsync(id);
            if (caseStatus == null)
            {
                return NotFound();
            }

            CaseStatus = caseStatus;

            var dependencyMessage = await BuildDependencyMessageAsync(id.Value);
            if (dependencyMessage != null)
            {
                ModelState.AddModelError(string.Empty, dependencyMessage);
                return Page();
            }

            try
            {
                _context.CaseStatuses.Remove(CaseStatus);
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = $"Case Status '{CaseStatus.Name}' has been deleted successfully.";
                return RedirectToPage("./Index");
            }
            catch (DbUpdateException ex)
            {
                // Race: a dependent record may have been added after the pre-check.
                _logger.LogWarning(
                    ex,
                    "Unable to delete case status {CaseStatusId} because related records still reference it.",
                    id.Value);

                _context.Entry(CaseStatus).State = EntityState.Unchanged;

                var raceMessage = await BuildDependencyMessageAsync(id.Value)
                    ?? BuildFallbackDependencyMessage(CaseStatus.Name);
                ModelState.AddModelError(string.Empty, raceMessage);
                return Page();
            }
        }

        private async Task<string?> BuildDependencyMessageAsync(int caseStatusId)
        {
            var caseCount = await _context.Cases
                .IgnoreQueryFilters()
                .CountAsync(c => c.ConfirmationStatusId == caseStatusId && !c.IsDeleted);

            var outbreakCount = await _context.Outbreaks
                .IgnoreQueryFilters()
                .CountAsync(o => o.ConfirmationStatusId == caseStatusId && !o.IsDeleted);

            var definitionCount = await _context.CaseDefinitions
                .CountAsync(d => d.ConfirmationStatusId == caseStatusId);

            var historyCount = await _context.CaseClassificationHistory
                .IgnoreQueryFilters()
                .CountAsync(h =>
                    h.FromConfirmationStatusId == caseStatusId
                    || h.ToConfirmationStatusId == caseStatusId);

            var hl7ConfigCount = await _context.DiseaseHL7MatchingConfigs
                .CountAsync(c => c.PartialMatchConfirmationStatusId == caseStatusId);

            if (caseCount == 0
                && outbreakCount == 0
                && definitionCount == 0
                && historyCount == 0
                && hl7ConfigCount == 0)
            {
                return null;
            }

            var parts = new List<string>();
            if (caseCount > 0)
            {
                parts.Add($"{caseCount} case(s)");
            }

            if (outbreakCount > 0)
            {
                parts.Add($"{outbreakCount} outbreak(s)");
            }

            if (definitionCount > 0)
            {
                parts.Add($"{definitionCount} case definition(s)");
            }

            if (historyCount > 0)
            {
                parts.Add($"{historyCount} case-classification history record(s)");
            }

            if (hl7ConfigCount > 0)
            {
                parts.Add($"{hl7ConfigCount} HL7 partial-match configuration(s)");
            }

            return $"'{CaseStatus.Name}' cannot be deleted because it is still referenced by {string.Join(", ", parts)}. Reassign those records or deactivate the status instead.";
        }

        private static string BuildFallbackDependencyMessage(string statusName) =>
            $"'{statusName}' cannot be deleted because it is still referenced by other records. Reassign those records or deactivate the status instead.";
    }
}

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Sentinel.Data;
using Sentinel.Models;
using Sentinel.Models.Lookups;
using Sentinel.Pages.Settings.CaseStatuses;

namespace Sentinel.Tests.Pages.Settings.CaseStatuses;

public sealed class CaseStatusDeleteModelTests : IDisposable
{
    private readonly ApplicationDbContext _context;

    public CaseStatusDeleteModelTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        _context = new ApplicationDbContext(options);
    }

    public void Dispose() => _context.Dispose();

    [Fact]
    public async Task OnPostAsync_UnusedStatus_DeletesAndRedirects()
    {
        var status = new CaseStatus { Name = "Unused", IsActive = true };
        _context.CaseStatuses.Add(status);
        await _context.SaveChangesAsync();

        var model = CreateModel();

        var result = await model.OnPostAsync(status.Id);

        var redirect = Assert.IsType<RedirectToPageResult>(result);
        Assert.Equal("./Index", redirect.PageName);
        Assert.False(await _context.CaseStatuses.AnyAsync(s => s.Id == status.Id));
        Assert.Equal(
            "Case Status 'Unused' has been deleted successfully.",
            model.TempData["SuccessMessage"]);
    }

    [Fact]
    public async Task OnPostAsync_StatusUsedByOutbreak_ReturnsPageWithValidationMessage()
    {
        var status = new CaseStatus { Name = "Confirmed", IsActive = true };
        _context.CaseStatuses.Add(status);
        await _context.SaveChangesAsync();

        _context.Outbreaks.Add(new Outbreak
        {
            Name = "Cluster A",
            ConfirmationStatusId = status.Id,
            StartDate = DateTime.UtcNow.Date,
            CreatedDate = DateTime.UtcNow
        });
        await _context.SaveChangesAsync();

        var model = CreateModel();

        var result = await model.OnPostAsync(status.Id);

        Assert.IsType<PageResult>(result);
        Assert.False(model.ModelState.IsValid);
        var error = Assert.Single(
            model.ModelState[string.Empty]!.Errors.Select(e => e.ErrorMessage));
        Assert.Contains("cannot be deleted", error);
        Assert.Contains("1 outbreak(s)", error);
        Assert.Contains("Reassign those records or deactivate the status instead", error);
        Assert.True(await _context.CaseStatuses.AnyAsync(s => s.Id == status.Id));
        Assert.True(await _context.Outbreaks.AnyAsync(o => o.ConfirmationStatusId == status.Id));
    }

    private DeleteModel CreateModel()
    {
        var httpContext = new DefaultHttpContext();
        var model = new DeleteModel(_context, NullLogger<DeleteModel>.Instance)
        {
            PageContext = new PageContext
            {
                HttpContext = httpContext,
                ViewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary())
            },
            TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>())
        };
        return model;
    }
}

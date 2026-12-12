using Domain.Constants;
using Filters;
using Food.Models.LoginGallery;
using Food.Services.LoginGallery;
using Microsoft.AspNetCore.Mvc;
using Services.SessionServices;

namespace Food.Areas.Admin.Controllers;

[Area("Admin")]
[UserAuthorize(IsPublic: true)]
[AutoValidateAntiforgeryToken]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class LoginGalleryController(LoginGalleryStore store, ILogger<LoginGalleryController> logger) : Controller
{
    private bool IsAdmin => HttpContext.Session.GetUser() is { IsEnabled: true, RoleId: RoleConstant.Admin };

    [HttpGet("/Admin/LoginGallery")]
    public IActionResult Index()
    {
        if (!IsAdmin) return Forbid();
        ViewBag.Error = TempData["GalleryError"];
        ViewBag.Success = TempData["GallerySuccess"];
        return View(store.List());
    }

    [HttpPost("/Admin/LoginGallery/Save"), RequestSizeLimit(6 * 1024 * 1024), RequestFormLimits(MultipartBodyLengthLimit = 6 * 1024 * 1024)]
    public async Task<IActionResult> Save(LoginGalleryForm form, CancellationToken cancellationToken)
    {
        if (!IsAdmin) return Forbid();
        try
        {
            await store.SaveAsync(form, cancellationToken);
            TempData["GallerySuccess"] = form.Id.HasValue ? "تصویر صفحه ورود ویرایش شد." : "تصویر جدید به صفحه ورود اضافه شد.";
        }
        catch (InvalidOperationException ex)
        {
            TempData["GalleryError"] = ex.Message;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "Could not save login gallery image.");
            TempData["GalleryError"] = "ذخیره تصویر انجام نشد؛ دسترسی پوشه ذخیره‌سازی سرور را بررسی کنید.";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("/Admin/LoginGallery/Delete")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        if (!IsAdmin) return Forbid();
        try
        {
            TempData["GallerySuccess"] = await store.DeleteAsync(id, cancellationToken)
                ? "تصویر از صفحه ورود حذف شد."
                : "تصویر موردنظر پیدا نشد.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "Could not delete login gallery image. ImageId: {ImageId}", id);
            TempData["GalleryError"] = "حذف تصویر انجام نشد؛ دسترسی پوشه ذخیره‌سازی سرور را بررسی کنید.";
        }
        return RedirectToAction(nameof(Index));
    }
}

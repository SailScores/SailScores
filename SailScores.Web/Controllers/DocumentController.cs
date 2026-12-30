using Ganss.Xss;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SailScores.Identity.Entities;
using SailScores.Web.Authorization;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services.Interfaces;
using System.IO;
using System.Text;
using System.Web;
using SailScores.Web.Mapping;
using IAuthorizationService = SailScores.Web.Services.Interfaces.IAuthorizationService;

namespace SailScores.Web.Controllers;

public class DocumentController : Controller
{


    private readonly CoreServices.IClubService _clubService;
    private readonly IDocumentService _documentService;
    private readonly IAuthorizationService _authService;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IHtmlSanitizer _sanitizer;
    private readonly IRedirectHelper _redirectHelper;

    public DocumentController(
        CoreServices.IClubService clubService,
        IDocumentService regattaDocumentService,
        IAuthorizationService authService,
        UserManager<ApplicationUser> userManager,
        IHtmlSanitizer sanitizer,
        IRedirectHelper redirectHelper)
    {
        _clubService = clubService;
        _documentService = regattaDocumentService;
        _authService = authService;
        _userManager = userManager;
        _sanitizer = sanitizer;
        _redirectHelper = redirectHelper;
    }

    [Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
    public async Task<ActionResult> Create(
        string clubInitials,
        Guid regattaId,
        string returnUrl = null)
    {

        ViewData["ReturnUrl"] = returnUrl;
        var vm = await _documentService.GetDocumentUploadForRegatta(
            clubInitials,
            regattaId);

        return View(vm);
    }

    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> Create(
        string clubInitials,
        DocumentWithOptions model,
        string returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        try
        {
            var clubId = await _clubService.GetClubId(clubInitials);
            model.ClubId = clubId;
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            model.CreatedBy = await GetUserStringAsync();
            model.CreatedDate = DateTime.UtcNow;
            model.CreatedLocalDate = DateTime.UtcNow.AddMinutes(0 - model.TimeOffset);
            await _documentService.SaveNew(model);
            return _redirectHelper.SafeRedirect(Url, Request, returnUrl, "Index", "Admin");
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
        catch
        {
            // todo: include error message in vm to indicate not saved.
            DocumentWithOptions vm;
            if (model.RegattaId.HasValue)
            {
                vm = await _documentService.GetDocumentUploadForRegatta(
                    clubInitials,
                    model.RegattaId.Value);
                
            } else
            {
                vm = model;
            }
            return View(vm);
        }
    }

    public async Task<FileStreamResult> GetDocument(Guid id)
    {
        var doc = await _documentService.GetDocument(id);

        var stream = new MemoryStream();
        stream.Write(doc.FileContents, 0, doc.FileContents.Length);
        stream.Position = 0;

        var extension = GetExtensionFromMimeType(doc.ContentType);
        if(extension == "jpe")
        {
            extension = "jpg";
        }
        if (!String.IsNullOrWhiteSpace(extension) &&
            !String.IsNullOrWhiteSpace(doc.Name) &&
            !doc.Name.EndsWith(extension))
        {
            doc.Name = doc.Name + "." +extension;
        }
        Response.Headers.Append("Content-Disposition", InlineAndEncodeFileNameRFC2231(doc.Name));
        return new FileStreamResult(stream, doc.ContentType);        
    }

    private static string GetExtensionFromMimeType(string contentType)
    {
        return contentType?.ToLowerInvariant() switch
        {
            "image/jpeg" => "jpg",
            "image/png" => "png",
            "image/gif" => "gif",
            "image/webp" => "webp",
            "application/pdf" => "pdf",
            "text/plain" => "txt",
            "text/html" => "html",
            "application/json" => "json",
            "application/xml" => "xml",
            "text/csv" => "csv",
            _ => null
        };
    }

    private static string InlineAndEncodeFileNameRFC2231(string fileName)
    {
        if(String.IsNullOrWhiteSpace(fileName))
        {
            return $"inline=true";
        }
        StringBuilder encodedFilename = new ();
        byte[] bytes = Encoding.UTF8.GetBytes(fileName);

        foreach (byte b in bytes)
        {
            if (b > 127 || b == ' ' || b == '%' || b == '"' || b == ';' || b == '\\')
            {
                encodedFilename.AppendFormat("%{0:X2}", b);
            }
            else
            {
                encodedFilename.Append((char)b);
            }
        }

        return $"inline=true;filename*=UTF-8''{encodedFilename}";
    }

    [Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
    public async Task<ActionResult> Update(
        string clubInitials,
        Guid id,
        string returnUrl = null)
    {
        try
        {
            ViewData["ReturnUrl"] = returnUrl;
            var doc =
                await GetClubDocumentAsync(clubInitials, id);
            if (doc == null)
            {
                return Unauthorized();
            }
            return View(doc.ToWithOptions());
        }
        catch
        {
            // todo: add error message to vm.
            return RedirectToAction("Index", "Admin");
        }
    }


    [Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
    [HttpPost]
    [ActionName("Update")]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> PostUpdate(
        string clubInitials,
        DocumentWithOptions model,
        string returnUrl = null)
    {
        try
        {
            ViewData["ReturnUrl"] = returnUrl;

            model.ClubId = await _clubService.GetClubId(clubInitials);
            model.CreatedBy = await GetUserStringAsync();
            model.CreatedDate = DateTime.UtcNow;
            model.CreatedLocalDate = DateTime.UtcNow.AddMinutes(0 - model.TimeOffset);
            await _documentService.UpdateDocument(model);

            return _redirectHelper.SafeRedirect(Url, Request, returnUrl, "Index", "Admin");
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
        catch (Exception)
        {
            ModelState.AddModelError(String.Empty, "Problems updating the document.");
            return View(model);
        }
    }


    [Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
    public async Task<ActionResult> Delete(
        string clubInitials,
        Guid id,
        string returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        var document = await GetClubDocumentAsync(clubInitials, id);
        if (document == null)
        {
            return Unauthorized();
        }
        return View(document);
    }

    [Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> PostDelete(
        string clubInitials,
        Guid id,
        string returnUrl = null)
    {
        if (await GetClubDocumentAsync(clubInitials, id) == null)
        {
            return Unauthorized();
        }
        try
        {
            await _documentService.Delete(id);

            return _redirectHelper.SafeRedirect(Url, Request, returnUrl, "Index", "Admin");
        }
        catch
        {
            var fleet = await _documentService.GetDocument(id);
            return View(fleet);
        }
    }

    // Null when the document doesn't exist or belongs to another club.
    private async Task<Core.Model.Document> GetClubDocumentAsync(string clubInitials, Guid id)
    {
        Core.Model.Document document;
        try
        {
            document = await _documentService.GetSkinnyDocument(id);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        return document?.ClubId == await _clubService.GetClubId(clubInitials)
            ? document
            : null;
    }

    private async Task<string> GetUserStringAsync()
    {
        var user = await _userManager.GetUserAsync(User);
        return user.GetDisplayName();
    }
}

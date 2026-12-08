using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Ottoman.Api.Auth;
using Ottoman.Application.Catalog;
using Ottoman.Application.Common;
using Ottoman.Domain;

namespace Ottoman.Api.Controllers;

/// <summary>CRUD of a reference list of names. Writing is the admin's; who may read is set by the derived controller.</summary>
public abstract class ReferenceListController(IReferenceList list) : ControllerBase
{
    [HttpGet]
    public async Task<IReadOnlyList<ReferenceDto>> List(
        [FromQuery] int page = 1, [FromQuery] int pageSize = PageQuery.MaxPageSize, CancellationToken ct = default)
    {
        var result = await list.ListAsync(new PageQuery(page, pageSize), ct);
        // How often an entry is used says something about the business: only the admin gets the number.
        if (!User.IsInRole(Roles.Admin))
            result = new PagedResult<ReferenceDto>(result.Items.Select(x => x with { InUse = 0 }).ToList(), result.TotalCount);
        return this.Page(result);
    }

    [HttpPost]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ReferenceDto>> Add(ReferenceRequest request, CancellationToken ct)
    {
        var result = await list.AddAsync(request.Name, ct);
        return result.Succeeded ? StatusCode(StatusCodes.Status201Created, result.Value) : this.ToActionResult(result);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ReferenceDto>> Update(int id, ReferenceRequest request, CancellationToken ct) =>
        this.ToActionResult(await list.UpdateAsync(id, request.Name, ct));

    [HttpDelete("{id:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) =>
        this.ToNoContent(await list.DeleteAsync(id, ct));
}

/// <summary>The categories a service can belong to.</summary>
[ApiController]
[Route("api/v1/service-categories")]
[Authorize(Policy = Policies.AdminOnly)]
public class ServiceCategoriesController(IServiceCategories categories) : ReferenceListController(categories);

/// <summary>The cities orders are delivered to; any signed-in user reads them (the checkout offers them).</summary>
[ApiController]
[Route("api/v1/cities")]
[Authorize]
public class CitiesController(ICities cities) : ReferenceListController(cities);

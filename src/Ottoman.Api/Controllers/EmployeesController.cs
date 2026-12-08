using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Ottoman.Api.Auth;
using Ottoman.Api.Filters;
using Ottoman.Application.Common;
using Ottoman.Application.Employees;
using Ottoman.Application.Images;
using Ottoman.Application.Scheduling;
using Ottoman.Domain;

namespace Ottoman.Api.Controllers;

[ApiController]
[Route("api/v1/employees")]
[Authorize]
public class EmployeesController(
    IEmployeeService employees, IAvailabilityService availability, IImageAttachments images,
    Ottoman.Application.Reservations.IReservationService reservations) : ControllerBase
{
    private bool IsAdmin => User.IsInRole(Roles.Admin);
    private bool IsAdminOrSelf(string id) => IsAdmin || User.UserId() == id;

    /// <summary>Active employees for clients; admins may include inactive ones and see contact details.</summary>
    [HttpGet]
    public async Task<IReadOnlyList<EmployeeDto>> List(
        [FromQuery] string? search,
        [FromQuery] bool includeInactive = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PageQuery.MaxPageSize,
        CancellationToken ct = default) =>
        this.Page(await employees.PageAsync(includeInactive && IsAdmin, IsAdmin, search, new PageQuery(page, pageSize), ct));

    [HttpGet("{id}")]
    public async Task<ActionResult<EmployeeDto>> Get(string id, CancellationToken ct) =>
        this.ToActionResult(await employees.GetAsync(id, IsAdmin, ct));

    [HttpPost]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<EmployeeDto>> Create(CreateEmployeeRequest request, CancellationToken ct)
    {
        var result = await employees.CreateAsync(request, ct);
        return result.Succeeded
            ? CreatedAtAction(nameof(Get), new { id = result.Value!.Id }, result.Value)
            : this.ToActionResult(result);
    }

    [HttpPut("{id}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<EmployeeDto>> Update(string id, UpdateEmployeeRequest request, CancellationToken ct) =>
        ScheduleChange(await employees.UpdateAsync(id, request, ct), "Uposlenik ima buduće rezervacije.");

    /// <summary>Soft delete (see <see cref="IEmployeeService.DeleteAsync"/>).</summary>
    [HttpDelete("{id}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        var outcome = await employees.DeleteAsync(id, ct);
        return outcome.Result.Succeeded
            ? NoContent()
            : ScheduleChange(outcome, "Uposlenik ima buduće rezervacije.").Result!;
    }

    [HttpPut("{id}/services")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<EmployeeDto>> SetServices(string id, SetEmployeeServicesRequest request, CancellationToken ct) =>
        this.ToActionResult(await employees.SetServicesAsync(id, request.ServiceIds, ct));

    [HttpPut("{id}/photo")]
    [Authorize(Policy = Policies.AdminOnly)]
    [RejectOversizedUpload]
    [RequestSizeLimit(ImageUpload.RequestLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = ImageUpload.FormLimit)]
    public async Task<ActionResult<EmployeeDto>> SetPhoto(string id, IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        var set = await images.SetEmployeePhotoAsync(id, stream, ct);
        return this.ToActionResult(set.Succeeded ? await employees.GetAsync(id, true, ct) : set.As<EmployeeDto>());
    }

    [HttpDelete("{id}/photo")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<EmployeeDto>> ClearPhoto(string id, CancellationToken ct)
    {
        var cleared = await images.ClearEmployeePhotoAsync(id, ct);
        return this.ToActionResult(cleared.Succeeded ? await employees.GetAsync(id, true, ct) : cleared.As<EmployeeDto>());
    }

    // ----- schedule (admin, or the employee for their own)

    [HttpGet("{id}/working-hours")]
    [Authorize(Policy = Policies.Staff)]
    public async Task<ActionResult<IReadOnlyList<WorkingHoursDto>>> GetWorkingHours(string id, CancellationToken ct) =>
        IsAdminOrSelf(id) ? this.ToActionResult(await employees.GetWorkingHoursAsync(id, ct)) : throw new ForbiddenException();

    [HttpPut("{id}/working-hours")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<IReadOnlyList<WorkingHoursDto>>> SetWorkingHours(
        string id, SetWorkingHoursRequest request, CancellationToken ct) =>
        ScheduleChange(await employees.SetWorkingHoursAsync(id, request, ct), "Novo radno vrijeme ne pokriva buduće rezervacije.");

    /// <summary>
    /// A refused change carries the affected bookings (same shape as for time off), so the app can list them and let
    /// the admin move or cancel each one before saving again.
    /// </summary>
    private ActionResult<T> ScheduleChange<T>(ScheduleChangeOutcome<T> outcome, string title)
    {
        if (outcome.Result.Status != ResultStatus.Conflict || outcome.Clashes.Count == 0)
            return this.ToActionResult(outcome.Result);
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status409Conflict,
            Title = title,
            Detail = outcome.Result.Error,
        };
        problem.Extensions["clashes"] = outcome.Clashes;
        return Conflict(problem);
    }

    [HttpGet("{id}/time-off")]
    [Authorize(Policy = Policies.Staff)]
    public async Task<ActionResult<IReadOnlyList<TimeOffDto>>> ListTimeOff(
        string id, [FromQuery] int page = 1, [FromQuery] int pageSize = PageQuery.MaxPageSize, CancellationToken ct = default)
    {
        if (!IsAdminOrSelf(id)) throw new ForbiddenException();
        var result = await employees.PageTimeOffAsync(id, new PageQuery(page, pageSize), ct);
        return result.Succeeded ? Ok(this.Page(result.Value!)) : this.ToActionResult(result).Result!;
    }

    [HttpPost("{id}/time-off")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<TimeOffDto>> AddTimeOff(string id, CreateTimeOffRequest request, CancellationToken ct)
    {
        var outcome = await employees.AddTimeOffAsync(id, request, ct);
        if (outcome.Result.Status != ResultStatus.Conflict) return this.ToActionResult(outcome.Result);

        // Refused because it overlaps bookings: the list travels with the message so the app can show it and ask
        // whether to add the time off anyway (the same request with force=true).
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status409Conflict,
            Title = "Odsustvo se preklapa s rezervacijama.",
            Detail = outcome.Result.Error,
        };
        problem.Extensions["clashes"] = outcome.Clashes;
        return Conflict(problem);
    }

    [HttpDelete("{id}/time-off/{timeOffId:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> RemoveTimeOff(string id, int timeOffId, CancellationToken ct) =>
        this.ToNoContent(await employees.RemoveTimeOffAsync(id, timeOffId, ct));

    // ----- availability

    /// <summary>
    /// Start times for the chosen services. Default is the curated offer; <c>allTimes=true</c> lists every 5-minute start.
    /// </summary>
    /// <summary>Which days of a month can still be booked (the dots of the booking calendar).</summary>
    [HttpGet("{id}/availability/month")]
    public async Task<ActionResult<MonthAvailabilityDto>> MonthAvailability(
        string id,
        [FromQuery] DateOnly month,
        [FromQuery] int[] serviceIds,
        CancellationToken ct = default) =>
        this.ToActionResult(await availability.GetMonthAsync(id, month, serviceIds, ct));

    [HttpGet("{id}/availability")]
    public async Task<ActionResult<AvailabilityDto>> Availability(
        string id,
        [FromQuery] DateOnly date,
        [FromQuery] int[] serviceIds,
        [FromQuery] bool allTimes = false,
        [FromQuery] int? excludeReservationId = null,
        CancellationToken ct = default) =>
        this.ToActionResult(await availability.GetAsync(
            id, date, serviceIds, allTimes, await OwnExclusionAsync(excludeReservationId, ct), ct));

    /// <summary>
    /// The reservation whose own time may be shown as free (when it is being moved): any for the admin, only their own
    /// for a client. For anyone else, or someone else's reservation, the parameter has no effect.
    /// </summary>
    private async Task<int?> OwnExclusionAsync(int? reservationId, CancellationToken ct)
    {
        if (reservationId is not { } rid) return null;
        if (IsAdmin) return rid;
        if (!User.IsInRole(Roles.Client)) return null;
        // GetAsync is scoped to the caller: a client only ever finds their own reservation.
        return (await reservations.GetAsync(User.ToActor(), rid, ct)).Succeeded ? rid : null;
    }
}

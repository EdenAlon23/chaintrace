using ChainTrace.Api.Auth;
using ChainTrace.Api.Contracts;
using ChainTrace.Services.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChainTrace.Api.Controllers;

/// <summary>User administration. No self-registration: in a police tool, accounts are issued, not created by visitors.</summary>
[ApiController]
[Route("api/v1/users")]
[Authorize(Policy = AuthConstants.AdminPolicy)]
public sealed class UsersController(UserService userService) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<UserDto>> Create(CreateUserRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (user, error) = await userService.CreateAsync(
            request.Email, request.DisplayName, request.Role, request.Password, cancellationToken);

        return error switch
        {
            CreateUserError.None => CreatedAtAction(nameof(Get), new { id = user!.Id }, UserDto.From(user)),
            CreateUserError.EmailTaken => Problem(statusCode: StatusCodes.Status409Conflict, title: "A user with this email already exists."),
            CreateUserError.WeakPassword => Problem(statusCode: StatusCodes.Status400BadRequest, title: "Password must be 12 to 128 characters."),
            _ => Problem(statusCode: StatusCodes.Status500InternalServerError),
        };
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<UserDto>> Get(Guid id, CancellationToken cancellationToken)
    {
        var user = await userService.FindAsync(id, cancellationToken);
        return user is null ? NotFound() : UserDto.From(user);
    }
}

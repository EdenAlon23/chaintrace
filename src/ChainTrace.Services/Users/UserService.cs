using ChainTrace.Core.Abstractions;
using ChainTrace.Core.Identity;

namespace ChainTrace.Services.Users;

public enum CreateUserError
{
    None = 0,
    EmailTaken = 1,
    WeakPassword = 2,
}

public sealed class UserService(IUserRepository users, IUnitOfWork unitOfWork, IPasswordHasher passwordHasher, TimeProvider timeProvider)
{
    public async Task<(User? User, CreateUserError Error)> CreateAsync(
        string email, string displayName, UserRole role, string password, CancellationToken cancellationToken = default)
    {
        if (!PasswordPolicy.IsAcceptable(password))
        {
            return (null, CreateUserError.WeakPassword);
        }

        var normalizedEmail = User.NormalizeEmail(email);
        if (await users.FindByEmailAsync(normalizedEmail, cancellationToken).ConfigureAwait(false) is not null)
        {
            return (null, CreateUserError.EmailTaken);
        }

        var user = User.Create(normalizedEmail, displayName, passwordHasher.Hash(password), role, timeProvider.GetUtcNow());
        users.Add(user);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (user, CreateUserError.None);
    }

    public Task<User?> FindAsync(Guid id, CancellationToken cancellationToken = default) => users.FindByIdAsync(id, cancellationToken);

    /// <summary>
    /// Creates the first admin from configuration when the database has no users yet.
    /// Does nothing once any user exists, so a leaked bootstrap secret cannot create a second admin later.
    /// </summary>
    public async Task<bool> EnsureBootstrapAdminAsync(string? email, string? password, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password)
            || await users.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        var (user, error) = await CreateAsync(email, "Administrator", UserRole.Admin, password, cancellationToken).ConfigureAwait(false);
        return error == CreateUserError.None && user is not null;
    }
}

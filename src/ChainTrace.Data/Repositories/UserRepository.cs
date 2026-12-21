using ChainTrace.Core.Abstractions;
using ChainTrace.Core.Identity;
using Microsoft.EntityFrameworkCore;

namespace ChainTrace.Data.Repositories;

internal sealed class UserRepository(ChainTraceDbContext context) : IUserRepository
{
    public Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken = default) =>
        context.Users.SingleOrDefaultAsync(user => user.Email == normalizedEmail, cancellationToken);

    public Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        context.Users.SingleOrDefaultAsync(user => user.Id == id, cancellationToken);

    public Task<bool> AnyAsync(CancellationToken cancellationToken = default) => context.Users.AnyAsync(cancellationToken);

    public void Add(User user) => context.Users.Add(user);
}

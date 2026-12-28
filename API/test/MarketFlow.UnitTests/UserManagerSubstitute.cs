using MarketFlow.Domain.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace MarketFlow.UnitTests;


internal static class UserManagerSubstitute
{
    public static UserManager<User> Create()
    {
        var store = Substitute.For<IUserStore<User>>();

        return Substitute.ForPartsOf<UserManager<User>>(
            store,
            Options.Create(new IdentityOptions()),
            new PasswordHasher<User>(),
            Array.Empty<IUserValidator<User>>(),
            Array.Empty<IPasswordValidator<User>>(),
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            Substitute.For<IServiceProvider>(),
            NullLogger<UserManager<User>>.Instance);
    }
}

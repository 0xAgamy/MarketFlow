using MarketFlow.Domain.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MarketFlow.Infrastructure.Config;

public class PendingRegistrationConfiguration : IEntityTypeConfiguration<PendingRegisteration>
{
    public void Configure(EntityTypeBuilder<PendingRegisteration> builder)
    {
        builder.HasIndex(x => x.NormalizedEmail).IsUnique();
    }
}

using System.Text.Json;
using MarketFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MarketFlow.Infrastructure.Data;

public static class StoreContextSeed
{
    private const string ProductsResourceName = "MarketFlow.Infrastructure.Data.SeedData.products.json";

    public static async Task SeedAsync(StoreContext context)
    {
        if (await context.Products.AnyAsync())
            return;

        await using var stream = typeof(StoreContextSeed).Assembly
            .GetManifestResourceStream(ProductsResourceName)
            ?? throw new InvalidOperationException(
                $"Embedded seed resource '{ProductsResourceName}' was not found.");

        var products = await JsonSerializer.DeserializeAsync<List<Product>>(stream);
        if (products is null) return;

        context.Products.AddRange(products);
        await context.SaveChangesAsync();
    }
}

using MarketFlow.Api.Extensions;
using MarketFlow.Api.Middlewares;
using MarketFlow.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.LoadExternalConfiguration();
builder.Services.AddApiServices();
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

app.UseMiddleware<ExceptionMiddleware>();

app.UseCors(x => x.AllowAnyHeader().AllowAnyMethod()
    .WithOrigins("http://localhost:4200", "https://localhost:4200"));

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseAuthorization();

app.MapControllers();

await app.SeedDatabaseAsync();

app.Run();

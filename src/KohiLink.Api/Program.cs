using KohiLink.Api.Endpoints;
using KohiLink.Application.Accounts;
using KohiLink.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddScoped<RegisterCustomerHandler>();
builder.Services.AddScoped<CreateDriverHandler>();
builder.Services.AddScoped<ListDriversHandler>();
builder.Services.AddScoped<ChangeTemporaryPasswordHandler>();
builder.Services.AddScoped<SignInHandler>();
builder.Services.AddKohiLinkInfrastructure(builder.Configuration);
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/health", () => Results.Ok(new { status = "Healthy" }));
app.MapCustomerRegistration();
app.MapDriverAccounts();
app.MapTemporaryPasswordChange();
app.MapSignIn();

if (!app.Environment.IsEnvironment("Testing"))
{
    await app.Services.MigrateDatabaseAsync();
}

await app.RunAsync();

public partial class Program { }

using NetSuiteDashboard.Components;
using NetSuiteDashboard.Modules;
using NetSuiteDashboard.NetSuite;
using NetSuiteDashboard.Services;

// `dotnet run -- --generate-key C:\NetSuiteKeys` creates the key pair for NetSuite's M2M setup and exits.
if (args.Contains("--generate-key"))
    return KeyGenerator.Run(args);

var builder = WebApplication.CreateBuilder(args);

// ---- NetSuite connection -------------------------------------------------------------
builder.Services.AddOptions<NetSuiteOptions>().Bind(builder.Configuration.GetSection(NetSuiteOptions.Section));
builder.Services.AddOptions<ModuleOptions>().Bind(builder.Configuration.GetSection(ModuleOptions.Section));

builder.Services.AddHttpClient(NetSuiteTokenProvider.HttpClientName, (sp, http) =>
{
    var seconds = builder.Configuration.GetValue<int?>("NetSuite:RequestTimeoutSeconds") ?? 120;
    http.Timeout = TimeSpan.FromSeconds(seconds);
    http.DefaultRequestHeaders.UserAgent.ParseAdd("NetSuiteDashboard/1.0");
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<NetSuiteTokenProvider>();
builder.Services.AddSingleton<SuiteQlClient>();
builder.Services.AddSingleton<CachedQueryService>();
builder.Services.AddSingleton<ModuleCatalog>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<FilterState>();

// ---- UI -------------------------------------------------------------------------------
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddHealthChecks();

var app = builder.Build();

// `dotnet run -- --dump-sql` prints every query the dashboard runs (for review in NetSuite) and exits.
if (args.Contains("--dump-sql"))
{
    SqlDump.Print(app.Services.GetRequiredService<ModuleCatalog>());
    return 0;
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseAntiforgery();

// NOTE: this dashboard has no login of its own. Put it behind your SSO
// (e.g. AddAuthentication().AddMicrosoftIdentityWebApp / OpenIdConnect + RequireAuthorization)
// before exposing it outside a trusted network: it can read everything the NetSuite role can.

app.MapExportEndpoints();
app.MapHealthChecks("/health");
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();
return 0;

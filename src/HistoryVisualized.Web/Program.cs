var builder = WebApplication.CreateBuilder(args);
builder.Services.AddResponseCompression();
var app = builder.Build();

app.UseResponseCompression();
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    // Ask the browser to recheck files, so a new import or edit shows up on a normal reload.
    OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache",
});
app.Run();

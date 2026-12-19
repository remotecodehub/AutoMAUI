using AutoMAUI.Client.Shared;
using AutoMAUI.Client.Shared.DependencyInjection;
using AutoMAUI.Client.Shared.Services;
using AutoMAUI.Client.Web.Services;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

builder.RootComponents.Add<Routes>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddSingleton<IFormFactor, FormFactor>();
builder.Services.AddAutoMauiClientShared(options =>
{
    options.HostName = "WebAssembly";
});

await builder.Build().RunAsync();

using ArduinoWebController.Hubs;
using ArduinoWebController.Models;
using ArduinoWebController.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorPages();
builder.Services.AddSignalR();

builder.Services.AddSingleton<MachineState>();
builder.Services.AddSingleton<ArduinoSerialService>();
builder.Services.AddSingleton<ArduinoCommandQueue>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
}

app.UseStaticFiles();
app.UseRouting();

app.MapRazorPages();
app.MapHub<ArduinoHub>("/arduinoHub");

app.Run();

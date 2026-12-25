using System.IO.Ports;
using TenTecWebControl.Pegasus;
using TenTecWebControl.Rigctld;

// Ten-Tec Web Control: Pegasus (Model 550).
// Content root is the app's own folder, so the page is found however the app is started.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory });
builder.WebHost.UseUrls(Environment.GetEnvironmentVariable("TTWC_URLS") ?? "http://0.0.0.0:5080");
builder.Services.AddSingleton<SettingsStore>(_ => new SettingsStore(Environment.GetEnvironmentVariable("TTWC_SETTINGS_DIR")));
builder.Services.AddSingleton<PegasusRadio>();
builder.Services.AddHostedService<RigctldServer>();

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();

var api = app.MapGroup("/api");

var version = typeof(PegasusRadio).Assembly
    .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
    .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion.Split('+')[0] ?? "";
api.MapGet("/version", () => version);
api.MapGet("/ports", () => SerialPort.GetPortNames().Order().Append(PegasusRadio.SimulatorPort));
api.MapGet("/state", (PegasusRadio radio) => radio.Snapshot());

api.MapPost("/connect", (PegasusRadio radio, ConnectRequest req) =>
{
    if (string.IsNullOrWhiteSpace(req.Port)) return Results.BadRequest("Choose a port");
    radio.Connect(req.Port.Trim());
    return Results.Ok();
});
api.MapPost("/disconnect", (PegasusRadio radio) => { radio.Disconnect(); return Results.Ok(); });

// Partial settings: only the fields sent are changed.
api.MapPost("/settings", (PegasusRadio radio, SettingsPatch p) =>
{
    if (p.Mode is not null) radio.SetMode(p.Mode);
    return radio.Update(s => s with
    {
        FrequencyHz = p.FrequencyHz ?? s.FrequencyHz,
        FilterHz = p.FilterHz ?? s.FilterHz,
        Volume = p.Volume ?? s.Volume,
        RfGain = p.RfGain ?? s.RfGain,
        Agc = p.Agc ?? s.Agc,
        NoiseReduction = p.NoiseReduction ?? s.NoiseReduction,
        AutoNotch = p.AutoNotch ?? s.AutoNotch,
        NoiseBlanker = p.NoiseBlanker ?? s.NoiseBlanker,
        Attenuator = p.Attenuator ?? s.Attenuator,
        Squelch = p.Squelch ?? s.Squelch,
        StepHz = p.StepHz ?? s.StepHz,
        Rit = p.Rit ?? s.Rit,
        RitHz = p.RitHz ?? s.RitHz,
    });
});
api.MapGet("/bands", () => Bands.All);
api.MapPost("/band", (PegasusRadio radio, BandRequest req) =>
    radio.PickBand(req.Name ?? "") is RxSettings s ? Results.Ok(s) : Results.BadRequest("No such band"));

// VFO A and B, kept by the app: the Pegasus has one receiver and no VFOs of its own.
api.MapPost("/vfo", (PegasusRadio radio, VfoRequest req) =>
    radio.SelectVfo(req.Name) is RxSettings s ? Results.Ok(s) : Results.BadRequest("The VFO is A or B"));
api.MapPost("/vfo/copy", (PegasusRadio radio) => radio.CopyVfo());

// Memories: the Pegasus has none, so the app keeps them in its settings file.
api.MapGet("/memories", (PegasusRadio radio) => radio.Memories);
api.MapPost("/memories", (PegasusRadio radio, MemoryRequest req) =>
    radio.SaveMemory(req.Name) is Memory m ? Results.Ok(m) : Results.BadRequest($"The memory list is full ({PegasusRadio.MaxMemories}). Delete one first."));
api.MapPost("/memories/{id:int}/recall", (PegasusRadio radio, int id) =>
    radio.RecallMemory(id) is RxSettings s ? Results.Ok(s) : Results.NotFound("No such memory"));
api.MapPut("/memories/{id:int}", (PegasusRadio radio, int id, MemoryRequest req) =>
    radio.RenameMemory(id, req.Name) ? Results.Ok() : Results.NotFound("No such memory"));
api.MapDelete("/memories/{id:int}", (PegasusRadio radio, int id) =>
    radio.DeleteMemory(id) ? Results.Ok() : Results.NotFound("No such memory"));
api.MapPost("/tune", (PegasusRadio radio, TuneRequest req) => { radio.Tune(Math.Clamp(req.Steps, -1000, 1000)); return radio.Settings; });

// Transmit. Nothing here keys the radio: only a program on the CAT port can (RigctldServer), and only while unlocked.
api.MapPost("/transmit/unlock", (PegasusRadio radio, UnlockRequest r) => !r.Confirm ? Results.BadRequest("Not confirmed") : radio.Unlock() is string why ? Results.BadRequest(why) : Results.Ok());
api.MapPost("/transmit/stop", (PegasusRadio radio) => { radio.Lock("stopped from the page"); return Results.Ok(); });
api.MapPost("/transmit/settings", (PegasusRadio radio, TransmitPatch p) => radio.UpdateTransmit(t => t with
{
    PowerPercent = p.PowerPercent ?? t.PowerPercent,
    AudioGain = p.AudioGain ?? t.AudioGain,
    AllowNetwork = p.AllowNetwork ?? t.AllowNetwork,
}));

// Simulator only, for testing without a radio.
api.MapPost("/sim/powercycle", (PegasusRadio radio) => radio.SimulatePowerCycle() ? Results.Ok() : Results.BadRequest("Not using the simulator"));
api.MapPost("/sim/knob", (PegasusRadio radio, TuneRequest req) => radio.SimulateKnob((short)Math.Clamp(req.Steps, -100, 100)) ? Results.Ok() : Results.BadRequest("Not using the simulator"));

app.Lifetime.ApplicationStopping.Register(() => app.Services.GetRequiredService<PegasusRadio>().Dispose());

var startPort = app.Services.GetRequiredService<SettingsStore>().Load().Port;
if (Environment.GetEnvironmentVariable("TTWC_AUTOCONNECT") == "1" && startPort.Length > 0)
    app.Services.GetRequiredService<PegasusRadio>().Connect(startPort);

// Open the page in the browser on start. TTWC_NO_BROWSER=1 for test runs.
if (Environment.GetEnvironmentVariable("TTWC_NO_BROWSER") != "1" && OperatingSystem.IsWindows())
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("http://localhost:5080") { UseShellExecute = true }); }
        catch (Exception) { }
    });

Console.WriteLine($"Ten-Tec Web Control {version}: open http://localhost:5080 in your browser. Close this window to stop it.");
app.Run();

record ConnectRequest(string Port);
record TuneRequest(int Steps);
record BandRequest(string? Name);
record VfoRequest(string? Name);
record MemoryRequest(string? Name);
record SettingsPatch(int? FrequencyHz, string? Mode, int? FilterHz, int? Volume, int? RfGain, int? Agc,
    bool? NoiseReduction, bool? AutoNotch, int? NoiseBlanker, bool? Attenuator, int? Squelch, int? StepHz,
    bool? Rit, int? RitHz);
// A JSON body, so that another web site can't unlock transmit through the operator's browser.
record UnlockRequest(bool Confirm);
record TransmitPatch(int? PowerPercent, int? AudioGain, bool? AllowNetwork);

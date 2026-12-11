using System.Net.Http.Json;
using System.Text.Json;
namespace PegasusFDR;
internal sealed record PilotInfo(string Pid, string Name);
internal sealed record Booking(long Id, string FlightNumber, string Departure, string Arrival, string AircraftType, string Registration);
internal sealed record LoginResponse(string Token, PilotInfo Pilot);
internal sealed record BookingResponse(Booking? Booking);
internal sealed class ApiRejectedException(string message,int status) : Exception(message) { public int Status {get;}=status; }
internal sealed record FlightReply(string State, string? Result, long? ReportId, decimal? Score);
internal sealed record FlightPayload(double Lat,double Lon,double Alt,double Speed,bool Ground,bool Brake,bool EnginesOff,bool ParkValid,bool Door,bool Stand,bool Slew,string Model,string Type,string Ipc,string[] Events);
internal sealed class ApiClient : IDisposable
{
    // Only the official HTTPS server. Never bypass certificate errors.
    private readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri("https://virtualpegasus.com/fdr-api.php"), Timeout = TimeSpan.FromSeconds(15) };
    private string? token;
    private static readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web);
    private async Task<T> Call<T>(object payload)
    {
        using var response = await http.PostAsJsonAsync("", payload, json);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        if (!response.IsSuccessStatusCode || !doc.RootElement.TryGetProperty("ok", out var ok) || !ok.GetBoolean())
            throw new ApiRejectedException(doc.RootElement.TryGetProperty("error",out var err) ? err.GetString() ?? "Server request failed." : "Server request failed.",(int)response.StatusCode);
        var data = doc.RootElement.Deserialize<T>(json);
        if (data is null) throw new InvalidOperationException("Invalid server response.");
        return data;
    }
    public async Task<PilotInfo> LoginAsync(string identity, string password) {
        var result = await Call<LoginResponse>(new { action="login", identity, password }); token=result.Token; return result.Pilot;
    }
    public async Task<Booking?> BookingAsync() => (await Call<BookingResponse>(new {action="booking",token})).Booking;
    public Task<FlightReply> FlightAsync(string action,string session,long bookingId,FlightPayload sample) => Call<FlightReply>(new {action,token,session,bookingId,sample});
    public Task<FlightReply> AbortAsync(string session,string reason) => Call<FlightReply>(new {action="abort",token,session,reason});
    public async Task LogoutAsync() { if(token is null)return; try { await Call<JsonElement>(new {action="logout",token}); } finally {token=null;} }
    public void Dispose() { token=null; http.Dispose(); }
}

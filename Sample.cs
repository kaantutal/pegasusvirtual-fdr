namespace PegasusFDR;
internal sealed record Sample(DateTimeOffset Utc, double GroundSpeedKt, double AltitudeFt,
    double VerticalSpeedFpm, bool OnGround, int EngineCount, bool Engine1Firing,
    bool Engine2Firing, double Engine1N2, double Engine2N2, bool ParkingBrake,
    bool ParkingDataValid, AircraftIdentity Aircraft, QualityTelemetry Quality, bool? ExitOneOpen = null, double? Latitude = null, double? Longitude = null, int? ParkingBrakeRaw = null);

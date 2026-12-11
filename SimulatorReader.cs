using FSUIPC;
namespace PegasusFDR;
// Read-only IPC: no simulator control or offset writes.
internal sealed class SimulatorReader : IDisposable
{
    private readonly Offset<long> latitude = new("Position", 0x0560);
    private readonly Offset<long> longitude = new("Position", 0x0568);
    private (double?,double?) ReadPosition() {
        try { FSUIPCConnection.Process("Position");
            double lat=latitude.Value * (90.0 / (10001750.0 * 4294967296.0));
            double lon=longitude.Value * (360.0 / 18446744073709551616.0);
            if(Math.Abs(lat)<=90 && Math.Abs(lon)<=180 && (Math.Abs(lat)>0.000001||Math.Abs(lon)>0.000001))return (lat,lon);
        } catch(FSUIPCException) {} return (null,null);
    }
    private readonly Offset<int> speed = new(0x02B4);
    private readonly Offset<long> altitude = new(0x0570);
    private readonly Offset<int> verticalSpeed = new(0x02C8);
    private readonly Offset<short> ground = new(0x0366);
    private readonly Offset<short> engineCount = new(0x0AEC);
    private readonly Offset<short> engine1 = new(0x0894);
    private readonly Offset<short> engine2 = new(0x092C);
    private readonly Offset<ushort> n2Engine1 = new(0x0896);
    private readonly Offset<ushort> n2Engine2 = new(0x092E);
    private readonly Offset<short> parkBrake = new("ParkingBrake", 0x0BC8);
    private int? ReadParkingBrake() {
        try { FSUIPCConnection.Process("ParkingBrake"); return parkBrake.Value; }
        catch (FSUIPCException) { return null; }
    }
    // Aircraft title and current aircraft path are documented 256-byte IPC strings.
    // Separate groups let one unsupported identity offset fail without losing telemetry.
    private readonly Offset<string> aircraftTitle = new("AircraftTitle", 0x3D00, 256);
    private readonly Offset<string> aircraftPath = new("AircraftPath", 0x3C00, 256);
    private readonly Offset<byte> exitFlags = new("DoorState", 0x3367);
    private bool? ReadExitOne() {
        try { FSUIPCConnection.Process("DoorState"); return (exitFlags.Value & 1) != 0; }
        catch (FSUIPCException) { return null; }
    }
    private readonly Offset<short> leftBrake = new("QualityBrakes", 0x0BC4);
    private readonly Offset<short> rightBrake = new("QualityBrakes", 0x0BC6);
    private readonly Offset<short> slew = new("QualitySlew", 0x05DC);
    private readonly Offset<ushort> simRate = new("QualityRate", 0x0C1A);
    private readonly Offset<int> ias = new("QualityIAS", 0x02BC);
    private readonly Offset<int> pitch = new("QualityPitch", 0x0578);
    private readonly Offset<int> bank = new("QualityBank", 0x057C);
    private readonly Offset<double> gForce = new("QualityG", 0x1140);
    private readonly Offset<short> paused = new("QualityPause", 0x0264);
    private readonly Offset<byte> stall = new("QualityStall", 0x036C);
    private readonly Offset<byte> overspeed = new("QualityOverspeed", 0x036D);
    private readonly Offset<ushort> lights = new("QualityLights", 0x0D0C);
    // Standard IPC channels. Optional groups fail independently; no writes to simulator.
    private readonly Offset<ushort> n1a = new("Q_N1", 0x0898), n1b = new("Q_N1", 0x0930);
    private readonly Offset<uint> heading = new("Q_Heading", 0x0580);
    private readonly Offset<int> radioHeight = new("Q_AGL", 0x31E4);
    private readonly Offset<int> touchVs = new("Q_TouchVS", 0x030C);
    private readonly Offset<short> touchG = new("Q_TouchG", 0x11B8);
    private readonly Offset<byte> flapExceeded = new("Q_Flap", 0x0B4E), gearExceeded = new("Q_Flap", 0x0B4F);
    private readonly Offset<double> reverse1 = new("Q_Reverse", 0x207C), reverse2 = new("Q_Reverse", 0x217C);
    private readonly Offset<int> fuelWeight = new("Q_Fuel", 0x126C);
    private T? TryQuality<T>(string group, Func<T?> read) where T:struct {
        try { FSUIPCConnection.Process(group); return read(); } catch(FSUIPCException) { return null; }
    }
    private static double? FiniteRange(double v,double min,double max)=>double.IsFinite(v)&&v>=min&&v<=max?v:null;
    private QualityTelemetry ReadQuality(AircraftIdentity identity, bool? exit) {
        int? l=null,r=null,sl=null,rate=null;
        try { FSUIPCConnection.Process("QualityBrakes"); if(leftBrake.Value>=0 && rightBrake.Value>=0) { l=leftBrake.Value; r=rightBrake.Value; } } catch(FSUIPCException) { }
        try { FSUIPCConnection.Process("QualitySlew"); if(slew.Value is 0 or 1) sl=slew.Value; } catch(FSUIPCException) { }
        try { FSUIPCConnection.Process("QualityRate"); if(simRate.Value>=32 && simRate.Value<=32768) rate=simRate.Value; } catch(FSUIPCException) { }
        double? airspeed=null, pitchDeg=null, bankDeg=null, g=null;
        bool? isPaused=null;
        // Candidate standard IPC channels; recorded scores remain provisional until tested per add-on.
        try { FSUIPCConnection.Process("QualityIAS"); if(ias.Value>=0 && ias.Value<=128000) airspeed=ias.Value/128.0; } catch(FSUIPCException) { }
        try { FSUIPCConnection.Process("QualityPitch"); pitchDeg=-pitch.Value*360.0/4294967296.0; } catch(FSUIPCException) { }
        try { FSUIPCConnection.Process("QualityBank"); bankDeg=bank.Value*360.0/4294967296.0; } catch(FSUIPCException) { }
        try { FSUIPCConnection.Process("QualityG"); if(double.IsFinite(gForce.Value)&&Math.Abs(gForce.Value)<=10) g=gForce.Value; } catch(FSUIPCException) { }
        try { FSUIPCConnection.Process("QualityPause"); if(paused.Value is 0 or 1) isPaused=paused.Value==1; } catch(FSUIPCException) { }
        bool? stallFlag=null, overFlag=null, beacon=null, landing=null, strobe=null;
        // FSUIPC standard fields; XPUIPC add-on mappings are not assumed equivalent.
        if(interfaceName=="FSUIPC"){
            try { FSUIPCConnection.Process("QualityStall"); if(stall.Value<=1)stallFlag=stall.Value==1; } catch(FSUIPCException) { }
            try { FSUIPCConnection.Process("QualityOverspeed"); if(overspeed.Value<=1)overFlag=overspeed.Value==1; } catch(FSUIPCException) { }
            try { FSUIPCConnection.Process("QualityLights"); if(lights.Value<=1023){ beacon=(lights.Value&2)!=0; landing=(lights.Value&4)!=0; strobe=(lights.Value&16)!=0; } } catch(FSUIPCException) { }
        }
        double? n1=null,hdg=null,agl=null,tdVs=null,tdG=null,fuel=null;
        bool? flapGear=null,rev=null;
        if(interfaceName is "FSUIPC" or "XPUIPC") {
            n1=TryQuality<double>("Q_N1",()=> n1a.Value<=24576 && n1b.Value<=24576 &&
                (!(engine1.Value!=0)||n1a.Value>0) && (!(engine2.Value!=0)||n1b.Value>0)
                ? Math.Max(n1a.Value,n1b.Value)*100.0/16384 : null);
            hdg=TryQuality<double>("Q_Heading",()=>heading.Value*360.0/4294967296.0);
        }
        // Extra MSFS fields are not assumed to exist in XPUIPC.
        if(interfaceName=="FSUIPC") {
            agl=TryQuality<double>("Q_AGL",()=>FiniteRange(radioHeight.Value/65536.0*3.280839895,-20,100000));
            tdVs=TryQuality<double>("Q_TouchVS",()=>FiniteRange(touchVs.Value/256.0*196.850394,-10000,0));
            tdG=TryQuality<double>("Q_TouchG",()=>FiniteRange(touchG.Value/625.0,0.1,10));
            flapGear=TryQuality<bool>("Q_Flap",()=>flapExceeded.Value<=1&&gearExceeded.Value<=1?flapExceeded.Value==1||gearExceeded.Value==1:null);
            rev=TryQuality<bool>("Q_Reverse",()=>FiniteRange(reverse1.Value,0,1)!=null&&FiniteRange(reverse2.Value,0,1)!=null?Math.Max(reverse1.Value,reverse2.Value)>0.05:null);
            fuel=TryQuality<double>("Q_Fuel",()=>fuelWeight.Value>0&&fuelWeight.Value<500000?fuelWeight.Value:null);
        }
        return new(l,r,sl,rate) { MaxN1=n1, Heading=hdg, HeightAgl=agl, RawTouchdownFpm=tdVs, RawTouchdownG=tdG, FuelPounds=fuel,
            FlapGearLimitExceeded=flapGear, Reverser=rev,
            DoorOpen=exit, Overspeed=overFlag, Stall=stallFlag, Beacon=beacon, LandingLights=landing, Strobe=strobe, Ias=airspeed, Pitch=pitchDeg, Bank=bankDeg, G=g, Paused=isPaused,
            Altitude=altitude.Value/4294967296.0*3.280839895,
            VerticalSpeed=verticalSpeed.Value/256.0*196.850394,
            EngineRunning=engine1.Value!=0||engine2.Value!=0 };
    }
    private string interfaceName = "Unknown";
    public bool Connected {get;private set;}
    public void Connect(string detectedInterface) { if(Connected)return; FSUIPCConnection.Open(); interfaceName=detectedInterface; Connected=true; }
    private AircraftIdentity ReadAircraft() {
        string? title=null,path=null;
        try { FSUIPCConnection.Process("AircraftTitle"); title=aircraftTitle.Value; } catch (FSUIPCException) { }
        try { FSUIPCConnection.Process("AircraftPath"); path=aircraftPath.Value; } catch (FSUIPCException) { }
        return AircraftApproval.Evaluate(interfaceName,title,path);
    }
    public Sample Read() {
        if(!Connected)throw new InvalidOperationException("Simulator not connected.");
        FSUIPCConnection.Process();
        if(ground.Value is not (0 or 1)) throw new InvalidOperationException("Invalid ground-state offset.");
        // The current approved fleet is twin-engine. Unknown/unsupported values fail closed.
        var pos=ReadPosition();
        var identity=ReadAircraft(); var exit=ReadExitOne(); var brakeRaw=ReadParkingBrake();
        bool valid=FlightRules.ValidParkingData(engineCount.Value,brakeRaw,speed.Value,n2Engine1.Value,n2Engine2.Value,identity)
            && (engine1.Value is 0 or 1) && (engine2.Value is 0 or 1);
        return new Sample(DateTimeOffset.UtcNow,speed.Value/65536.0*1.94384449,
            altitude.Value/4294967296.0*3.280839895,verticalSpeed.Value/256.0*196.850394,
            ground.Value==1,engineCount.Value,engine1.Value!=0,engine2.Value!=0,
            n2Engine1.Value*100.0/16384.0,n2Engine2.Value*100.0/16384.0,
            brakeRaw is >=30000,valid,identity,ReadQuality(identity,exit),exit,pos.Item1,pos.Item2,brakeRaw);
    }
    public void Dispose(){if(Connected){try{FSUIPCConnection.Close();}finally{Connected=false;}}}
}

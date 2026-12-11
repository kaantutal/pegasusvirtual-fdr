namespace PegasusFDR;

// All values refer to a desktop simulator recording. Null means unavailable.
internal sealed record QualityTelemetry(int? LeftBrake, int? RightBrake, int? Slew, int? SimRate)
{
    public double? Ias { get; init; }
    public double? Altitude { get; init; }
    public double? VerticalSpeed { get; init; }
    public double? Bank { get; init; }
    public double? Pitch { get; init; }
    public double? G { get; init; }
    public bool? Overspeed { get; init; }
    public bool? Stall { get; init; }
    public bool? Beacon { get; init; }
    public bool? LandingLights { get; init; }
    public bool? Strobe { get; init; }
    public bool? EngineRunning { get; init; }
    // Context fields require an add-on-specific, tested adapter. Never guess from speed alone.
    public bool? Taxi { get; init; }
    public bool? Turning { get; init; }
    public double? MaxN1 { get; init; }
    public double? Heading { get; init; }
    public double? RawTouchdownFpm { get; init; }
    public double? RawTouchdownG { get; init; }
    public double? FuelPounds { get; init; }
    public bool? DoorOpen { get; init; }
    public bool? FlapGearLimitExceeded { get; init; }
    public bool? Runway { get; init; }
    public bool? AltimeterMismatch { get; init; }
    public double? HeightAgl { get; init; }
    public bool? Approach { get; init; }
    public double? TouchdownFpm { get; init; }
    public double? TouchdownG { get; init; }
    public bool? Reverser { get; init; }
    public bool? TouchdownOutsideRunway { get; init; }
    public bool? FuelAddedInAir { get; init; }
    public bool? Teleport { get; init; }
    public bool? WrongArrival { get; init; }
    public bool? Paused { get; init; }
}
internal sealed record QualitySample(DateTimeOffset Utc, bool OnGround, bool ParkingBrake,
    bool Valid, double GroundSpeed, QualityTelemetry Data, bool BrakeVerified = true);
internal sealed record QualityEvent(DateTimeOffset Utc, string Code, string Detail, decimal Deduction);
internal sealed record PenaltyRule(string Code, string Label, decimal Points, int Samples, bool Cancel = false);
internal sealed class QualityRules
{
    internal static readonly PenaltyRule[] Catalog = {
        new("TAXI_SPEED", "Taxi speed", .25m, 3),
        new("TAXI_POWER", "Taxi engine power", .25m, 3),
        new("PARK_BRAKE", "Parking brake while moving", .25m, 1),
        new("DOOR", "Door violation", .40m, 3),
        new("LOW_ALT_SPEED", "Speed below 10,000 ft", .30m, 3),
        new("OVERSPEED_STALL", "Overspeed / stall", .75m, 3),
        new("ATTITUDE", "Excessive attitude", .40m, 3),
        new("G_FORCE", "G-force", .50m, 3),
        new("FLAP_GEAR", "Flap / gear limit", .40m, 3),
        new("BEACON", "Beacon light", .15m, 3),
        new("LANDING_LIGHT", "Landing lights", .15m, 3),
        new("STROBE", "Strobe light", .15m, 3),
        new("ALTIMETER", "Altimeter", .25m, 3),
        new("UNSTABLE_APPROACH", "Unstable approach", .40m, 3),
        new("HARD_LANDING", "Hard landing", .75m, 1),
        new("EARLY_REVERSE", "Early reverse", .50m, 1),
        new("OFF_RUNWAY", "Off-runway touchdown", 1.00m, 1),
        new("FUEL", "Fuel added in air", 1.00m, 3),
        new("SLEW", "Slew / teleport", 5.00m, 1, true),
        new("SIM_RATE", "Simulation rate above 1x", 5.00m, 1, true),
        new("WRONG_ARRIVAL", "Wrong arrival", 1.00m, 1)
    };
    private readonly Dictionary<string,int> streak = new();
    private readonly HashSet<string> covered = new(), issued = new();
    private QualitySample? previous;
    private DateTimeOffset? lastCounted;
    internal decimal Score { get; private set; } = 5m;
    internal bool Cancelled { get; private set; }
    internal List<QualityEvent> Events { get; } = new();
    internal int Samples { get; private set; }
    internal int CoveredCount => covered.Count;
    internal bool Observed(string code)=>covered.Contains(code);
    internal string[] NotEvaluated => Catalog.Where(r=>!covered.Contains(r.Code)).Select(r=>r.Code).ToArray();
    internal string Coverage => $"Samples: {Samples} | Observed rules: {CoveredCount}/{Catalog.Length} | Unverified rules are not scored";
    internal IEnumerable<QualityEvent> Observe(QualitySample s)
    {
        var added = new List<QualityEvent>();
        var dt = previous is null ? 0 : (s.Utc - previous.Utc).TotalSeconds;
        bool contiguous = dt > 0 && dt <= 2.5 && previous?.Valid == true && previous.Data.Paused != true;
        // A confirmed slew event is terminal even while paused or other channels are invalid.
        if(!Cancelled && (s.Data.Slew==1 || s.Data.Teleport==true)) {
            var ev=new QualityEvent(s.Utc,"SLEW","Slew / teleport — disqualified",Score);
            covered.Add("SLEW");issued.Add("SLEW");Score=0;Cancelled=true;Events.Add(ev);added.Add(ev);return added;
        }
        // A valid rate reading above 1x is terminal on its first observation.
        if(!Cancelled && s.Data.SimRate is >256) {
            var ev=new QualityEvent(s.Utc,"SIM_RATE","Simulation rate above 1x — disqualified",Score);
            covered.Add("SIM_RATE");issued.Add("SIM_RATE");Score=0;Cancelled=true;Events.Add(ev);added.Add(ev);return added;
        }
        if (!s.Valid || s.Data.Paused == true || Cancelled) { streak.Clear(); previous=s; lastCounted=null; return added; }
        if(lastCounted is DateTimeOffset counted && (s.Utc-counted).TotalSeconds < .75) return added;
        lastCounted=s.Utc;
        if (!contiguous) streak.Clear();
        Samples++;
        var d=s.Data;
        bool touchdown=contiguous && previous is { OnGround:false } && s.OnGround;
        // Three-valued logic: null remains unknown rather than false or zero.
        bool? Both(bool? a,bool? b)=>a==false||b==false?false:a==true&&b==true?true:null;
        bool? Either(bool? a,bool? b)=>a==true||b==true?true:a==false&&b==false?false:null;
        bool? Check(double? value,Func<double,bool> f)=>value is double x && double.IsFinite(x)?f(x):null;
        bool? Only(bool context,bool? value)=>context?value:null;
        void Rule(int i,bool? condition)
        {
            if(Cancelled)return;
            var r=Catalog[i];
            if(condition.HasValue)covered.Add(r.Code);
            streak[r.Code]=condition==true?streak.GetValueOrDefault(r.Code)+1:0;
            if(streak[r.Code]<r.Samples||!issued.Add(r.Code))return;
            decimal actual=r.Cancel?Score:Math.Min(Score,r.Points);
            Score-=actual; if(r.Cancel)Cancelled=true;
            var e=new QualityEvent(s.Utc,r.Code,r.Label+(r.Cancel?" — recording cancelled":""),actual);
            Events.Add(e); added.Add(e);
        }
        Rule(0, Only(s.OnGround&&d.Taxi==true,s.GroundSpeed>30?true:s.GroundSpeed<=15?false:d.Turning.HasValue?d.Turning.Value:null));
        Rule(1, Only(s.OnGround&&d.Taxi==true,Check(d.MaxN1,x=>x>40)));
        Rule(2, Only(s.BrakeVerified&&contiguous&&s.OnGround&&previous is {OnGround:true,ParkingBrake:false,BrakeVerified:true},s.ParkingBrake&&s.GroundSpeed>0.5));
        Rule(3, d.DoorOpen.HasValue ? Both(Either(d.EngineRunning,s.GroundSpeed>0.5),d.DoorOpen) : null);
        Rule(4, Only(!s.OnGround&&d.Altitude is <10000,Check(d.Ias,x=>x>250)));
        Rule(5, Only(!s.OnGround,Either(d.Overspeed,d.Stall)));
        Rule(6, Only(!s.OnGround,Either(Check(d.Bank,x=>Math.Abs(x)>35),Check(d.Pitch,x=>x>25||x< -15))));
        Rule(7, Only(!s.OnGround,Check(d.G,x=>x>2.5||x<0)));
        Rule(8,d.FlapGearLimitExceeded);
        Rule(9, Only(d.EngineRunning==true,d.Beacon.HasValue?!d.Beacon.Value:null));
        Rule(10, d.LandingLights.HasValue && (d.Runway==true||(!s.OnGround&&d.Altitude.HasValue)) ? (d.Runway==true||d.Altitude<10000?!d.LandingLights.Value:d.Altitude>10000&&d.LandingLights.Value):null);
        Rule(11, Only(!s.OnGround||d.Runway==true,d.Strobe.HasValue?!d.Strobe.Value:null));
        Rule(12,d.AltimeterMismatch);
        Rule(13, Only(!s.OnGround&&d.Approach==true&&d.HeightAgl is >=0 and <=1000,Check(d.VerticalSpeed,x=>x< -1000)));
        Rule(14, Only(touchdown,Either(Check(d.TouchdownFpm,x=>x< -600),Check(d.TouchdownG,x=>x>2.1))));
        Rule(15, Only(!s.OnGround,d.Reverser));
        Rule(16, Only(touchdown,d.TouchdownOutsideRunway));
        Rule(17, Only(!s.OnGround,d.FuelAddedInAir));
        Rule(18, Either(d.Slew.HasValue?d.Slew.Value==1:null,d.Teleport));
        Rule(19, d.SimRate.HasValue?d.SimRate.Value>256:null);
        Rule(20, Only(s.OnGround,d.WrongArrival));
        previous=s;
        return added;
    }
}

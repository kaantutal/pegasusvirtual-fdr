using PegasusFDR;
var tests = new (string Ipc,string Title,string Path,string? Type)[] {
    ("FSUIPC","Fenix A320 Air New Zealand","","A320"),
    ("FSUIPC","Airbus A320",@"Community\fnx-aircraft-320\SimObjects\Airplanes\FNX_320_IAE\aircraft.cfg","A320"),
    ("XPUIPC","ToLiss A320neo","","A20N"),
    ("XPUIPC","ToLiss A320ceo","","A320"),
    ("XPUIPC","Airbus A320",@"Aircraft\ToLissA320_V1p3\a320_StdDef.acf",null),
    ("XPUIPC","Airbus A320neo by ToLiss","","A20N"),
    ("XPUIPC","ToLiss A321neo","","A21N"),
    ("XPUIPC","ToLiss A321ceo","",null),
    ("XPUIPC","Zibo 737","","B738"),
    ("XPUIPC","Boeing 737-800",@"Aircraft\B737-800X\b738.acf","B738"),
    ("XPUIPC","LevelUp 737-800 V1","","B738"),
    ("XPUIPC","LevelUp 737-800 V2","","B738"),
    ("XPUIPC","Boeing 737-800",@"Aircraft\737NG_Series_V2\80NG.acf","B738"),
    ("XPUIPC","LevelUp 737-700 V2","",null),
    ("XPUIPC","Boeing 737-800",@"Aircraft\Laminar Research\Boeing B737-800\b738.acf",null),
    ("FSUIPC","PMDG 737-800","","B738"),
    ("FSUIPC","PMDG 737-700","",null),
    ("FSUIPC","FSLabs A321neo","","A21N"),
    ("FSUIPC","FlightSimLabs A321neo","","A21N"),
    ("FSUIPC","FSLabs A321ceo","",null),
    ("XPUIPC","FlightFactor A320","",null),
    ("FSUIPC","FlyByWire A320neo","",null),
    ("FSUIPC","Fenix A321","",null),
    ("FSUIPC","Fenix A319","",null),
    ("XPUIPC","ToLiss A319","",null),
    ("FSUIPC","Airbus A320","",null),
    ("Unknown","Fenix A320","",null),
    ("XPUIPC","Fenix A320","",null),
    ("FSUIPC","ToLiss A320neo","",null),
    ("XPUIPC","","",null),
    ("FSUIPC","Fenix A3200","",null),
    ("XPUIPC","ToLiss A321",@"Aircraft\ToLissA320\a320.acf",null)
};
foreach(var test in tests) {
    var result=AircraftApproval.Evaluate(test.Ipc,test.Title,test.Path);
    if(result.IcaoType!=test.Type || result.Approved!=(test.Type!=null))throw new Exception($"Unexpected approval: {test.Ipc}: {test.Title} => {result.IcaoType}");
}
Console.WriteLine($"Passed {tests.Length} aircraft approval cases.");
var t=DateTimeOffset.UtcNow;
QualitySample Q(int i,QualityTelemetry data,bool ground=false,bool park=false,double speed=0,bool valid=true)=>new(t.AddSeconds(i),ground,park,valid,speed,data);
void Check(bool condition,string message){if(!condition)throw new Exception(message);}
var baseline=new QualityTelemetry(null,null,0,256);
var cases=new (string code,QualityTelemetry data,bool ground,double speed)[] {
 ("TAXI_SPEED",baseline with {Taxi=true,Turning=false},true,31),
 ("TAXI_POWER",baseline with {Taxi=true,MaxN1=41},true,10),
 ("DOOR",baseline with {DoorOpen=true,EngineRunning=true},true,0),
 ("LOW_ALT_SPEED",baseline with {Altitude=9000,Ias=251},false,0),
 ("OVERSPEED_STALL",baseline with {Overspeed=true},false,0),
 ("ATTITUDE",baseline with {Bank=36},false,0),
 ("G_FORCE",baseline with {G=2.6},false,0),
 ("FLAP_GEAR",baseline with {FlapGearLimitExceeded=true},false,0),
 ("BEACON",baseline with {EngineRunning=true,Beacon=false},true,0),
 ("LANDING_LIGHT",baseline with {Altitude=9000,LandingLights=false},false,0),
 ("STROBE",baseline with {Strobe=false},false,0),
 ("ALTIMETER",baseline with {AltimeterMismatch=true},false,0),
 ("UNSTABLE_APPROACH",baseline with {Approach=true,HeightAgl=500,VerticalSpeed=-1001},false,0),
 ("EARLY_REVERSE",baseline with {Reverser=true},false,0),
 ("FUEL",baseline with {FuelAddedInAir=true},false,0),
 ("WRONG_ARRIVAL",baseline with {WrongArrival=true},true,0)
};
foreach(var x in cases){var q=new QualityRules();for(int i=0;i<8;i++)q.Observe(Q(i,x.data,x.ground,false,x.speed));Check(q.Events.Count==1&&q.Events[0].Code==x.code,"Rule: "+x.code);Check(q.Score==5m-QualityRules.Catalog.Single(r=>r.Code==x.code).Points,"Deduction: "+x.code);}
var parking=new QualityRules();parking.Observe(Q(0,baseline,true,false,5));parking.Observe(Q(1,baseline,true,true,5));Check(parking.Events.Single().Code=="PARK_BRAKE","Brake rising edge");
var landing=new QualityRules();landing.Observe(Q(0,baseline));landing.Observe(Q(1,baseline with {TouchdownFpm=-601,TouchdownOutsideRunway=true},true));Check(landing.Events.Any(e=>e.Code=="HARD_LANDING")&&landing.Events.Any(e=>e.Code=="OFF_RUNWAY"),"Touchdown events");
var slew=new QualityRules();slew.Observe(Q(0,baseline with {Slew=1}));Check(slew.Cancelled&&slew.Score==0&&slew.Events.Single().Code=="SLEW","Cancellation");
foreach(int rate in new[]{257,512,1024,2048}){
    var fast=new QualityRules();fast.Observe(Q(0,baseline with {SimRate=rate}));
    Check(fast.Cancelled&&fast.Score==0&&fast.Events.Single().Code=="SIM_RATE","Immediate simulation rate disqualification");
    fast.Observe(Q(1,baseline));Check(fast.Cancelled&&fast.Events.Count==1,"Disqualification is permanent for recording");
}
var ratePaused=new QualityRules();ratePaused.Observe(Q(0,baseline with {SimRate=512,Paused=true},valid:false));Check(ratePaused.Cancelled,"Valid acceleration channel cancels despite pause or other unavailable data");
foreach(int? rate in new int?[]{null,128,256}){var normal=new QualityRules();normal.Observe(Q(0,baseline with {SimRate=rate}));Check(!normal.Cancelled&&normal.Score==5,"No acceleration disqualification at or below 1x or missing rate");}
var unknown=new QualityRules();for(int i=0;i<8;i++)unknown.Observe(Q(i,new(null,null,null,null)));Check(unknown.Score==5&&unknown.Events.Count==0&&unknown.CoveredCount==0,"Unknown channels are not violations");
var gap=new QualityRules();foreach(int i in new[]{0,5,10})gap.Observe(Q(i,baseline with {Ias=300,Altitude=9000}));Check(gap.Events.Count==0,"Gap resets debounce");
var pause=new QualityRules();for(int i=0;i<5;i++)pause.Observe(Q(i,baseline with {Paused=true,Slew=1}));Check(pause.Cancelled,"Slew cancels even during pause");
Console.WriteLine("21-rule synthetic checks passed, including unavailable data and cancellation.");

var approved=AircraftApproval.Evaluate("FSUIPC","Fenix A320",null);
var parked=new Sample(DateTimeOffset.UtcNow,0,0,0,true,2,false,false,0,0,true,true,approved,baseline,true,40.9,29.3);
Check(FlightRules.ParkingBlock(parked)==null,"Parked ready");
Check(FlightRules.ParkingBlock(parked with {ParkingBrake=false})!=null,"Brake required");
Check(FlightRules.ParkingBlock(parked with {Engine1Firing=true})!=null,"Engine one running");
Check(FlightRules.ParkingBlock(parked with {Engine2Firing=true})!=null,"Engine two running");
Check(FlightRules.ParkingBlock(parked with {GroundSpeedKt=2})!=null,"Aircraft moving");
Check(FlightRules.ParkingBlock(parked with {OnGround=false})!=null,"Aircraft airborne");
Check(FlightRules.ParkingBlock(parked with {ParkingDataValid=false})!=null,"Missing parking data");
Check(FlightRules.StartDoorBlock(true,true)==null,"Front door open and confirmed");
Check(FlightRules.StartDoorBlock(true,false)!=null,"Door mapping not confirmed");
Check(FlightRules.StartDoorBlock(false,true)!=null,"Door closed");
Check(FlightRules.StartDoorBlock(null,true)!=null,"Door unavailable");
Console.WriteLine("Synthetic parking and start-door checks passed.");
var fslParking=parked with {Aircraft=AircraftApproval.Evaluate("FSUIPC","FSLabs A321neo",null),ParkingBrake=false};
Check(FlightRules.UsesManualParkingBrake(fslParking.Aircraft),"FSLabs manual brake available");
Check(FlightRules.ParkingBlock(fslParking)!=null,"FSLabs brake requires confirmation");
Check(FlightRules.ParkingBlock(fslParking,true)==null,"FSLabs manual brake confirmed");
Check(FlightRules.ParkingBlock(parked with {ParkingBrake=false},true)!=null,"Fenix brake still requires IPC");
Check(FlightRules.ParkingBlock(fslParking with {GroundSpeedKt=2},true)!=null,"Manual brake cannot allow moving aircraft");
Check(FlightRules.ParkingBlock(fslParking with {OnGround=false},true)!=null,"Manual brake cannot allow airborne aircraft");
Check(FlightRules.ParkingBlock(fslParking with {Engine1Firing=true},true)!=null,"Manual brake cannot allow running engine");
Check(FlightRules.ParkingBlock(fslParking with {ParkingDataValid=false},true)!=null,"Manual brake cannot allow missing parking data");
Check(FlightRules.ParkingBlock(fslParking with {Quality=baseline with {SimRate=512}},true)!=null,"Manual brake cannot allow high sim rate");
Check(FlightRules.ParkingBlock(fslParking with {Quality=baseline with {Slew=1}},true)!=null,"Manual brake cannot allow slew");
Check(FlightRules.StartDoorBlock(false,true)!=null,"Door still required");
Check(FlightRules.UsesManualFrontDoor(fslParking.Aircraft),"FSLabs manual door available");
Check(FlightRules.StartDoorBlock(false,true,FlightRules.UsesManualFrontDoor(fslParking.Aircraft))==null,"FSLabs closed IPC door with pilot confirmation");
Check(FlightRules.StartDoorBlock(null,true,FlightRules.UsesManualFrontDoor(fslParking.Aircraft))==null,"FSLabs missing IPC door with pilot confirmation");
Check(FlightRules.StartDoorBlock(true,false,FlightRules.UsesManualFrontDoor(fslParking.Aircraft))!=null,"FSLabs explicit door confirmation required");
Check(!FlightRules.ParkingBrakeSatisfied(fslParking with {ParkingBrake=true}),"FSLabs raw positive brake still requires confirmation");
Check(FlightRules.ValidParkingData(2,null,0,0,0,fslParking.Aircraft),"Missing FSLabs brake channel does not invalidate engine data");
Check(!FlightRules.ValidParkingData(2,null,0,0,0,approved),"Other aircraft still require readable brake");
Check(!FlightRules.ValidParkingData(1,null,0,0,0,fslParking.Aircraft),"FSLabs still requires twin-engine data");
Check(!FlightRules.ValidParkingData(2,null,-1,0,0,fslParking.Aircraft),"FSLabs invalid speed rejected");
Check(!FlightRules.ValidParkingData(2,null,0,65535,0,fslParking.Aircraft),"FSLabs invalid N2 rejected");
var fslQuality=new QualityRules();
for(int i=0;i<5;i++){
    var sim=fslParking with {Utc=fslParking.Utc.AddSeconds(i),GroundSpeedKt=5,ParkingBrake=i>0,ParkingBrakeRaw=i>0?32767:0,Quality=baseline with {DoorOpen=true,EngineRunning=true}};
    fslQuality.Observe(FlightRules.ForQuality(sim));
}
Check(!fslQuality.Observed("PARK_BRAKE")&&!fslQuality.Observed("DOOR"),"Unverified FSLabs channels not scored");
Check(!fslQuality.Events.Any(x=>x.Code is "PARK_BRAKE" or "DOOR"),"No false FSLabs brake or door penalties");
var fslRate=new QualityRules(); fslRate.Observe(FlightRules.ForQuality(fslParking with {Quality=baseline with {SimRate=512}}));
Check(fslRate.Cancelled,"FSLabs sim rate still cancels");
var fslSlew=new QualityRules(); fslSlew.Observe(FlightRules.ForQuality(fslParking with {Quality=baseline with {Slew=1}}));
Check(fslSlew.Cancelled,"FSLabs slew still cancels");
Console.WriteLine("FSLabs manual parking and door compatibility tests passed.");


var pmdgDoor=AircraftApproval.Evaluate("FSUIPC","PMDG 737-800",null);
Check(FlightRules.UsesManualFrontDoor(pmdgDoor),"PMDG manual confirmation enabled");
Check(!FlightRules.UsesManualFrontDoor(approved),"Fenix standard confirmation unchanged");
Check(!FlightRules.UsesManualFrontDoor(AircraftIdentity.Unknown),"Unknown aircraft not eligible");
Check(FlightRules.StartDoorBlock(false,true,true)==null,"PMDG manual confirmation with unmapped exit");
Check(FlightRules.StartDoorBlock(null,true,true)==null,"PMDG manual confirmation with unavailable exit");
Check(FlightRules.StartDoorBlock(false,false,true)!=null,"PMDG requires explicit confirmation");
Check(FlightRules.StartDoorBlock(true,false,true)!=null,"PMDG still requires explicit confirmation");
Console.WriteLine("PMDG manual door confirmation checks passed.");

// Update manifest tests: the update URL is derived only from an accepted release version.
var manifestJson = "{\"version\":\"0.2.9\",\"file\":\"PegasusFDR-0.2.9-Setup.exe\",\"size\":1234,\"sha256\":\"" + new string('a', 64) + "\",\"notes\":\"Test\"}";
var release = UpdateManifest.Parse(manifestJson);
Check(release.IsNewerThan(new Version(0, 2, 7)), "Newer update rejected");
Check(!release.IsNewerThan(release.Version), "Equal update accepted");
Check(!release.IsNewerThan(new Version(0, 3, 0)), "Downgrade accepted");
Check(release.InstallerUri.AbsoluteUri == "https://virtualpegasus.com/downloads/PegasusFDR-0.2.9-Setup.exe", "Update URL mismatch");
foreach (var invalid in new[] { manifestJson.Replace("0.2.9", "../0.2.9"), manifestJson.Replace("1234", "0"), manifestJson.Replace(new string('a',64), "bad"), manifestJson.Replace("PegasusFDR-0.2.9-Setup.exe", "other.exe") })
{
    bool rejected = false;
    try { UpdateManifest.Parse(invalid); } catch (InvalidDataException) { rejected = true; }
    Check(rejected, "Invalid manifest accepted");
}
Console.WriteLine("Update manifest cases passed.");

// Quality context tests exercise the raw-channel-to-rule wiring (not simulator compatibility).
var ctx=new QualityContext();var engine=new QualityRules();
for(int i=0;i<5;i++)engine.Observe(ctx.Enrich(Q(i,baseline with {MaxN1=45,Heading=90},true,false,32)));
Check(engine.Events.Any(e=>e.Code=="TAXI_SPEED")&&engine.Events.Any(e=>e.Code=="TAXI_POWER"),"Straight taxi channel wiring");
ctx=new QualityContext();engine=new QualityRules();
foreach(int i in Enumerable.Range(0,5))engine.Observe(ctx.Enrich(Q(i,baseline with {MaxN1=30,Heading=(358+3*i)%360},true,false,20)));
Check(engine.Events.Any(e=>e.Code=="TAXI_SPEED"),"Turning taxi, including heading wrap");
ctx=new QualityContext();engine=new QualityRules();
for(int i=0;i<8;i++)engine.Observe(ctx.Enrich(Q(i,baseline with {MaxN1=90,Heading=90},true,false,10+i*9)));
Check(!engine.Events.Any(e=>e.Code is "TAXI_SPEED" or "TAXI_POWER"),"Takeoff-like roll excluded");
ctx=new QualityContext();engine=new QualityRules();
engine.Observe(ctx.Enrich(Q(0,baseline with {HeightAgl=30,VerticalSpeed=-500},false,false,130)));
engine.Observe(ctx.Enrich(Q(1,baseline with {RawTouchdownFpm=-650},true,false,130)));
Check(engine.Events.Any(e=>e.Code=="HARD_LANDING"),"Held touchdown reading");
for(int i=2;i<6;i++)engine.Observe(ctx.Enrich(Q(i,baseline with {MaxN1=45,Heading=90},true,false,45)));
Check(!engine.Events.Any(e=>e.Code is "TAXI_SPEED" or "TAXI_POWER"),"Landing rollout excluded");
ctx=new QualityContext();engine=new QualityRules();
for(int i=0;i<5;i++)engine.Observe(ctx.Enrich(Q(i,baseline with {HeightAgl=500,VerticalSpeed=-1200},false)));
Check(engine.Events.Any(e=>e.Code=="UNSTABLE_APPROACH"),"Approach context");
ctx=new QualityContext();engine=new QualityRules();
for(int i=0;i<6;i++)engine.Observe(ctx.Enrich(Q(i,baseline with {FuelPounds=i<2?10000:10500})));
Check(engine.Events.Any(e=>e.Code=="FUEL"),"Persistent fuel increase");
ctx=new QualityContext();engine=new QualityRules();
for(int i=0;i<5;i++)engine.Observe(ctx.Enrich(Q(i,baseline with {MaxN1=null,Heading=null},true,false,35)));
Check(!engine.Events.Any(e=>e.Code is "TAXI_SPEED" or "TAXI_POWER"),"Unknown taxi context does not deduct");
Console.WriteLine("Quality context synthetic cases passed.");

// Compatibility policy regressions: no real simulator mapping is certified by these synthetic tests.
foreach(var test in tests.Where(x=>x.Type!=null && !x.Title.Contains("Fenix") && !x.Path.Contains("fnx-"))) {
    var id=AircraftApproval.Evaluate(test.Ipc,test.Title,test.Path);
    Check(FlightRules.UsesCustomCockpit(id),"Custom profile: "+id.ApprovedModel);
    var sample=parked with {Aircraft=id,ParkingBrake=false,ParkingBrakeRaw=0};
    Check(FlightRules.ParkingBlock(sample,true)==null,"Manual park: "+id.ApprovedModel);
    Check(FlightRules.ParkingBlock(sample)!=null,"No implicit parking confirmation");
    Check(FlightRules.ParkingBlock(sample with {Quality=baseline with {Paused=true}},true)!=null,"Paused start blocked");
    Check(FlightRules.StartDoorBlock(null,true,FlightRules.UsesManualFrontDoor(id))==null,"Manual door confirmation");
    var data=FlightRules.ForQuality(sample with {Quality=baseline with {DoorOpen=true,Beacon=false,Strobe=false,LandingLights=false,MaxN1=100,G=3,Stall=true,Ias=300,Altitude=9000}});
    Check(data.Data.DoorOpen==null&&data.Data.Beacon==null&&data.Data.MaxN1==null&&data.Data.G==null&&data.Data.Stall==null&&!data.BrakeVerified,"Unverified custom channels excluded");
    Check(data.Data.Ias==300&&data.Data.Altitude==9000&&data.Data.SimRate==256,"Common channels retained");
    var q=new QualityRules();for(int i=0;i<4;i++)q.Observe(data with {Utc=t.AddSeconds(i),OnGround=false});
    Check(q.Events.Count==1&&q.Events[0].Code=="LOW_ALT_SPEED","Common rules still operate: "+id.ApprovedModel);
    var cancel=new QualityRules();cancel.Observe(data with {Data=data.Data with {SimRate=512}});Check(cancel.Cancelled,"Sim rate still cancels");
}
var rapid=new QualityRules();for(int i=0;i<8;i++)rapid.Observe(Q(0,baseline with {Ias=300,Altitude=9000}) with {Utc=t.AddMilliseconds(i*50)});
Check(rapid.Events.Count==0,"Rapid duplicate observations do not satisfy three samples");
rapid.Observe(Q(1,baseline with {Ias=300,Altitude=9000}));rapid.Observe(Q(2,baseline with {Ias=300,Altitude=9000}));
Check(rapid.Events.Count==1,"Three spaced observations still penalize");
var invalidContext=new QualityContext();invalidContext.Enrich(Q(0,baseline));
var invalidTouch=invalidContext.Enrich(Q(1,baseline with {RawTouchdownFpm=-900},true,valid:false));
Check(invalidTouch.Data.TouchdownFpm==null,"Invalid ground sample cannot produce landing measurement");
Console.WriteLine("Custom cockpit compatibility and sample continuity cases passed.");

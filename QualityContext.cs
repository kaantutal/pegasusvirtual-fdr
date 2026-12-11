namespace PegasusFDR;

// Simulation-only phase estimates. No real aircraft operation or control.
// A taxi estimate is deliberately conservative without runway geometry.
internal sealed class QualityContext
{
    private QualitySample? previous;
    private bool rollout;
    private int slowGround;
    private double? fuelBaseline;
    internal QualitySample Enrich(QualitySample s)
    {
        var d=s.Data;
        double dt=previous==null?0:(s.Utc-previous.Utc).TotalSeconds;
        bool continuous=dt>=.75&&dt<=2.5&&s.Valid&&d.Paused!=true&&previous?.Valid==true&&previous.Data.Paused!=true;
        bool touchdown=continuous&&previous is {OnGround:false}&&s.OnGround;
        if(!s.Valid||d.Paused==true){
            fuelBaseline=null;slowGround=0;previous=s;
            return s with {Data=d with {Taxi=null,Turning=null,Approach=null,TouchdownFpm=null,TouchdownG=null,FuelAddedInAir=null}};
        }
        if(!continuous){fuelBaseline=null;slowGround=0;}
        if(touchdown||s.OnGround&&s.GroundSpeed>=60)rollout=true;
        if(!s.OnGround) {rollout=false;slowGround=0;}
        else if(rollout){slowGround=s.GroundSpeed<=20?slowGround+1:0;if(slowGround>=3)rollout=false;}
        bool? turning=null;
        if(continuous&&previous is {OnGround:true}&&s.OnGround&&d.Heading is double h&&previous.Data.Heading is double p){
            double delta=Math.Abs((h-p+540)%360-180);
            turning=delta/dt>=2.0;
        }
        bool? taxi=null;
        if(s.Valid&&d.Paused!=true){
            if(!s.OnGround||(s.BrakeVerified&&s.ParkingBrake)||s.GroundSpeed<=0.5||rollout)taxi=false;
            else if(continuous&&previous is {OnGround:true}&&d.MaxN1 is double n1){
                double acceleration=(s.GroundSpeed-previous.GroundSpeed)/dt;
                // Exclude takeoff-like power and acceleration and fast ground roll.
                taxi=s.GroundSpeed<60&&n1<65&&acceleration<1.5&&d.Reverser!=true;
            }
        }
        bool? approach=null;
        if(d.HeightAgl is double agl&&d.VerticalSpeed is double vs)approach=!s.OnGround&&agl>=0&&agl<=1000&&vs<0;
        bool? added=null;
        if(!s.OnGround&&continuous&&previous is {OnGround:false}&&s.Valid&&d.Paused!=true&&d.FuelPounds is double fuel){
            if(fuelBaseline==null||fuel<fuelBaseline.Value){fuelBaseline=fuel;}
            // Ignore tiny rounding / transient changes. Retain baseline until confirmed.
            bool high=fuel-fuelBaseline.Value>=220;
            added=high;
        }else {fuelBaseline=null;}
        // Use the held IPC touchdown rate, not a post-landing VSI; a zero channel is unknown.
        double? touchdownVs=touchdown&&d.RawTouchdownFpm is <0?d.RawTouchdownFpm:null;
        double? touchdownG=touchdown?d.RawTouchdownG:null;
        var result=s with {Data=d with {Taxi=taxi,Turning=turning,Approach=approach,TouchdownFpm=touchdownVs,TouchdownG=touchdownG,FuelAddedInAir=added}};
        previous=s;
        return result;
    }
}

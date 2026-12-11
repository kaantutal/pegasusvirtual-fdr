using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
namespace PegasusFDR;
internal sealed partial class FlightForm : Form
{
    private readonly ApiClient api;
    private readonly PilotInfo pilot;
    private string simName="IPC (auto)", ipcName="Unknown";
    private string? sessionKey, pendingAbort;
    private string abortReason="interrupted";
    private bool sending;
    private DateTimeOffset nextSend=DateTimeOffset.MinValue;
    private FlightPayload? finishPayload;
    private FlightPayload Payload(Sample s,bool stand=false,bool door=false) => new(
        s.Latitude ?? throw new InvalidOperationException("Position unavailable."), s.Longitude ?? throw new InvalidOperationException("Position unavailable."),
        s.AltitudeFt,s.GroundSpeedKt,s.OnGround,(stand?FlightRules.ParkingBrakeSatisfied(s,apronConfirmed.Checked):s.ParkingBrake),!s.Engine1Firing&&!s.Engine2Firing&&s.Engine1N2<=5&&s.Engine2N2<=5,
        s.ParkingDataValid,door,stand,s.Quality.Slew==1||quality?.Events.Any(e=>e.Code=="SLEW")==true,s.Aircraft.ApprovedModel??"",s.Aircraft.IcaoType??"",ipcName,quality?.Events.Select(e=>e.Code).Distinct().ToArray()??[]);
    private static bool PositionJump(Sample? a,Sample b) {
        if(a?.Latitude is not double lat || a.Longitude is not double lon || b.Latitude is not double lat2 || b.Longitude is not double lon2)return false;
        double dt=(b.Utc-a.Utc).TotalSeconds;if(dt<=0||dt>5)return false;
        double rad=Math.PI/180, x=Math.Pow(Math.Sin((lat2-lat)*rad/2),2)+Math.Cos(lat*rad)*Math.Cos(lat2*rad)*Math.Pow(Math.Sin((lon2-lon)*rad/2),2);
        double nm=3440.065*2*Math.Asin(Math.Sqrt(Math.Clamp(x,0,1)));
        return nm>Math.Max(3,dt*1500/3600+1);
    }
    private static string AbortResult(string? reason) => reason is "slew" or "sim-rate" ? reason : "interrupted";
    private void CancelSession(string reason) {
        if(sessionKey!=null){pendingAbort=sessionKey;abortReason=reason;sessionKey=null;}
        finishPayload=null;StopRecording(reason is "slew" or "sim-rate" ? "disqualified-"+reason : "interrupted");
        booking=null;apronConfirmed.Checked=false;bookingLabel.Text=reason=="sim-rate"?"DISQUALIFIED — simulation rate above 1x":reason=="slew"?"DISQUALIFIED — slew / teleport":"Recording interrupted";
        footer.Text=bookingLabel.Text;noticeText=bookingLabel.Text;noticeError=true;_ = SendAbort();
    }
    private async Task SendAbort(){
        if(pendingAbort==null||sending)return; sending=true;
        try{await api.AbortAsync(pendingAbort,abortReason);pendingAbort=null;}
        catch(Exception ex){Log("Abort confirmation pending: "+ex.Message);}
        finally{sending=false;RefreshControls();}
    }
    private async Task SendTelemetry(Sample s){
        if(sending||busy||sessionKey==null||writer==null||finishPayload!=null)return;
        sending=true;var key=sessionKey;nextSend=DateTimeOffset.UtcNow.AddSeconds(4);
        try{var reply=await api.FlightAsync("telemetry",key,booking!.Id,Payload(s));
            if(sessionKey==key&&reply.State!="active"){sessionKey=null;CancelSession(AbortResult(reply.Result));}
            else if(sessionKey==key){footer.Text="Live Map connected • recording";liveLink.Text="LIVE MAP · CONNECTED";liveLink.ForeColor=Green;}
        }catch(Exception ex){Log("Live Map update failed: "+ex.Message);footer.Text="Live Map reconnecting";liveLink.Text="LIVE MAP · RECONNECTING";liveLink.ForeColor=Amber;}
        finally{sending=false;if(pendingAbort!=null)_=SendAbort();RefreshControls();}
    }
    private DateTimeOffset nextProbe=DateTimeOffset.MinValue;
    private readonly SimulatorReader reader=new();
    private readonly System.Windows.Forms.Timer timer=new(){Interval=1000};
    private readonly ComboBox flightType=new(){DropDownStyle=ComboBoxStyle.DropDownList};
    private readonly Label bookingLabel=Theme.Label("No booking loaded.");
    private readonly Label simStatus=Theme.Label("Disconnected");
    private readonly Label aircraftStatus=Theme.Label("Unknown aircraft — not approved");
    private string? recordingAircraftKey;
    private readonly Label parkStatus=Theme.Label("Waiting for simulator data."), engineStatus=Theme.Label("—"), brakeStatus=Theme.Label("—");
    private readonly Label doorStatus=Theme.Label("Unavailable");
    private readonly CheckBox frontDoorConfirmed=new(){Text="Exit 1 matches the open front passenger door in this simulator",AutoSize=true};
    private QualityRules? quality;
    private QualityContext qualityContext=new();
    private readonly TextBox diagnostics=new(){Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,Dock=DockStyle.Fill,BackColor=Color.White,Font=new Font("Consolas",10),WordWrap=false};
    private readonly Label latestPenalty=Theme.Label("No penalties recorded.",true);
    private readonly ListView ruleList = new(){Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,GridLines=true,HeaderStyle=ColumnHeaderStyle.Nonclickable};
    private readonly Label qualityScore=Theme.Label("— / 5.00",true);
    private readonly Label liveQualityScore=Theme.Label("— / 5.00",true);
    private readonly Label qualityCoverage=Theme.Label("Awaiting recording");
    private readonly TextBox qualityLog=new(){Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,BackColor=Color.White};
    private readonly Label recorderStatus=Theme.Label("Load an active booking.");
    private readonly CheckBox apronConfirmed=new(){Text="I confirm the aircraft is at a terminal / apron stand (simulation)",AutoSize=true};
    private readonly Label phase=Theme.Label("—",true), speed=Theme.Label("—"), altitude=Theme.Label("—"), vs=Theme.Label("—"), elapsed=Theme.Label("00:00:00"), airborne=Theme.Label("00:00:00");
    private readonly Button load=Theme.Button("Load booking"), connect=Theme.Button("Retry connection"), start=Theme.FlightButton("Start Flight",true), end=Theme.FlightButton("End Flight",false);
    private readonly TextBox log=new(){Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,BackColor=Color.White};
    private readonly ToolStripStatusLabel footer=new(){Spring=true,TextAlign=ContentAlignment.MiddleLeft};
    private Booking? booking; private StreamWriter? writer; private string? file; private Sample? last; private bool seenAir, busy, closing;
    private int parkedSamples, airborneSamples; private bool landed; private DateTimeOffset nextBookingCheck=DateTimeOffset.MinValue;
    private TimeSpan airTime; private readonly Stopwatch clock=new(); private long lastTick;
    public FlightForm(ApiClient api,PilotInfo pilot){
        this.api=api;this.pilot=pilot; Text="PegasusFDR"; Theme.SetWindowIcon(this); Font=new Font("Segoe UI",9); BackColor=Theme.Paper; ClientSize=new Size(920,780); MinimumSize=new Size(720,640);StartPosition=FormStartPosition.CenterScreen;AutoScaleMode=AutoScaleMode.Dpi;
        tabs=new TabControl{Dock=DockStyle.Fill,Padding=new Point(18,7)};
        flightPage=new TabPage("Flight desk") {BackColor=Theme.Paper,Padding=new Padding(10)};var logs=new TabPage("Flight Log"){Padding=new Padding(10)};logs.Controls.Add(log);tabs.TabPages.Add(flightPage);tabs.TabPages.Add(logs);
        var evaluation=new TabPage("Flight Evaluation"){Padding=new Padding(10),BackColor=Theme.Paper};
        var qhead=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(4)};
        var qtitle=Theme.Label("Quality Score • Provisional",true); qualityCoverage.MaximumSize=new Size(600,0);qhead.Controls.Add(qtitle);qhead.Controls.Add(qualityScore);qhead.Controls.Add(qualityCoverage);
        qhead.Controls.Add(Theme.Label("Unverified channels: no deduction. Scores are provisional; the server receives recorded penalties."));
        evaluation.Controls.Add(qualityLog);evaluation.Controls.Add(qhead);tabs.TabPages.Add(evaluation);
        var rulesTab=new TabPage("Penalty Rules"){Padding=new Padding(10),BackColor=Theme.Paper};
        var list=ruleList;
        list.Columns.Add("Rule",210);list.Columns.Add("Deduction",85);list.Columns.Add("Policy",155);list.Columns.Add("Coverage",180);
        foreach(var rule in QualityRules.Catalog){var row=new ListViewItem(rule.Label);row.SubItems.Add(rule.Cancel?"Cancel":"-"+rule.Points.ToString("0.00",CultureInfo.InvariantCulture));row.SubItems.Add(rule.Samples==1?"Event / immediate":"3 consecutive samples");row.SubItems.Add("Not observed");list.Items.Add(row);}
        rulesTab.Controls.Add(list);tabs.TabPages.Add(rulesTab);
        var diagTab=new TabPage("Diagnostics"){Padding=new Padding(10),BackColor=Theme.Paper};
        var copyDiag=Theme.Button("Copy diagnostics");copyDiag.Dock=DockStyle.Top;
        copyDiag.Click+=(_,_)=>{try{if(diagnostics.Text.Length>0)Clipboard.SetText(diagnostics.Text);}catch(Exception ex){Log("Clipboard: "+ex.Message);}};
        diagTab.Controls.Add(diagnostics);diagTab.Controls.Add(copyDiag);tabs.TabPages.Add(diagTab);
        BuildFlightDesk();
        apronConfirmed.CheckedChanged+=(_,_)=>RefreshControls();frontDoorConfirmed.CheckedChanged+=(_,_)=>RefreshControls();
        var strip=new StatusStrip();strip.Items.Add(footer);strip.Items.Add(new ToolStripStatusLabel("Live ACARS • " + UpdateService.InstalledVersion));Controls.Add(tabs);Controls.Add(strip);Controls.Add(Theme.Header("PegasusFDR"));
        flightType.SelectedIndexChanged+=(_,_)=>{booking=null;apronConfirmed.Checked=false;nextBookingCheck=DateTimeOffset.MinValue;bookingLabel.Text=flightType.SelectedIndex==0?"No booking loaded.":"This flight type is not connected to the portal yet.";RefreshControls();};
        load.Click+=async (_,_)=>await LoadBooking();connect.Click+=(_,_)=>Connect(true);start.Click+=async (_,_)=>await Start();end.Click+=async (_,_)=>await End();timer.Tick+=(_,_)=>Tick();timer.Start(); FormClosing+=OnClosing;RefreshControls();footer.Text="Signed in • awaiting simulator";
        Shown+=async (_,_)=>{Connect(false);await LoadBooking();};
    }
    private void Log(string message){log.AppendText($"{DateTime.UtcNow:HH:mm:ss} UTC  {message}{Environment.NewLine}");}
    private bool BookingMatchesAircraft => booking != null && last?.Aircraft.Approved == true &&
        string.Equals(booking.AircraftType, last.Aircraft.IcaoType, StringComparison.OrdinalIgnoreCase);
    private bool ManualFrontDoor => FlightRules.UsesManualFrontDoor(last?.Aircraft);
    private string? DoorBlock => FlightRules.StartDoorBlock(last?.ExitOneOpen,frontDoorConfirmed.Checked,ManualFrontDoor);
    private bool ManualParkingBrake => FlightRules.UsesManualParkingBrake(last?.Aircraft);
    // Eligibility for ticking the confirmation. Start/End still require explicit pilot confirmation.
    private bool ParkedReady => reader.Connected && parkedSamples>=3 && FlightRules.ParkingBlock(last,ManualParkingBrake)==null;
    private void RefreshControls(){
        bool recording=writer!=null;
        flightType.Enabled=!recording&&!busy;load.Enabled=!recording&&!busy&&flightType.SelectedIndex==0;
        connect.Enabled=!reader.Connected&&!busy;
        apronConfirmed.Text=ManualParkingBrake ? "I confirm terminal / apron stand AND parking brake SET (simulation)" : "I confirm the aircraft is at a terminal / apron stand (simulation)";
        apronConfirmed.Enabled=ParkedReady&&!busy&&(!recording||landed);
        frontDoorConfirmed.Text=ManualFrontDoor ? "I confirm the front passenger door is open (simulation)" : "Exit 1 matches the open front passenger door in this simulator";
        frontDoorConfirmed.Enabled=!recording&&!busy&&ParkedReady&&(ManualFrontDoor||last?.ExitOneOpen==true);
        if(ManualParkingBrake)brakeStatus.Text=apronConfirmed.Checked?"PILOT CONFIRMED":"MANUAL CONFIRMATION REQUIRED";
        if(ManualFrontDoor)doorStatus.Text=frontDoorConfirmed.Checked?"Pilot-confirmed (not IPC verified)":"Manual confirmation required ("+last?.Aircraft.ApprovedModel+")";
        start.Enabled=!recording&&!busy&&!sending&&pendingAbort==null&&sessionKey==null&&ParkedReady&&DoorBlock==null&&apronConfirmed.Checked&&BookingMatchesAircraft&&flightType.SelectedIndex==0;
        end.Enabled=recording&&!busy&&!sending&&(finishPayload!=null||(seenAir&&landed&&ParkedReady&&apronConfirmed.Checked));
        recorderStatus.Text=busy?"Checking booking with server...":!recording&&booking==null?"Load an active booking."
            :!recording&&!BookingMatchesAircraft?"Booked aircraft type must match the recognized simulator add-on.":recording&&!seenAir?"End Flight requires an airborne flight and landing."
            :recording&&!landed?"Waiting for landing."
            :!ParkedReady?(FlightRules.ParkingBlock(last,ManualParkingBrake)??"Checking stable parking state...")
            :!apronConfirmed.Checked?(ManualParkingBrake?"Confirm terminal / apron stand and parking brake SET (manual).":"Confirm terminal / apron stand location.")
            :!recording&&DoorBlock!=null?DoorBlock
            :recording?"Ready to end flight.":"Ready to start flight.";
        RenderFlightDesk(recording);
    }
    private async Task LoadBooking(bool quiet=false){
        if(busy||writer!=null||pendingAbort!=null||sessionKey!=null||flightType.SelectedIndex!=0||closing)return;
        busy=true;RefreshControls();
        try{
            var previous=booking;booking=await api.BookingAsync();
            bookingLabel.Text=booking==null?"No active reservation. Book on the portal.":$"{booking.FlightNumber}  {booking.Departure} – {booking.Arrival}  {booking.Registration} / {booking.AircraftType}";
            if(previous!=booking){apronConfirmed.Checked=false;frontDoorConfirmed.Checked=false;}
            if(!quiet||previous!=booking)Log(bookingLabel.Text);
        }catch(Exception ex){booking=null;apronConfirmed.Checked=false;bookingLabel.Text="Booking unavailable.";if(!quiet){noticeText="BOOKING UNAVAILABLE: "+ex.Message;noticeError=true;}Log(ex.Message);}
        finally{busy=false;nextBookingCheck=DateTimeOffset.UtcNow.AddSeconds(30);RefreshControls();}
    }
    private void UpdateParking(Sample s){
        if(last?.Aircraft.Key!=s.Aircraft.Key){parkedSamples=0;apronConfirmed.Checked=false;frontDoorConfirmed.Checked=false;}
        last=s;
        aircraftStatus.Text=s.Aircraft.Approved ? s.Aircraft.ApprovedModel+" — Approved" : s.Aircraft.Title+" — Not approved";
        aircraftStatus.ForeColor=s.Aircraft.Approved?Color.FromArgb(34,117,64):Color.FromArgb(174,43,45);
        var block=FlightRules.ParkingBlock(s,FlightRules.UsesManualParkingBrake(s.Aircraft));
        parkedSamples=block==null?Math.Min(3,parkedSamples+1):0;
        engineStatus.Text=s.ParkingDataValid?$"1: {(s.Engine1Firing?"ON":"OFF")} ({s.Engine1N2:0.0}% N2) | 2: {(s.Engine2Firing?"ON":"OFF")} ({s.Engine2N2:0.0}% N2)":"Unavailable / unsupported";
        brakeStatus.Text=ManualParkingBrake ? (apronConfirmed.Checked?"PILOT CONFIRMED":"MANUAL CONFIRMATION REQUIRED") : s.ParkingDataValid?(s.ParkingBrake?"SET":"RELEASED"):"Unavailable";
        parkStatus.Text=block??(parkedSamples>=3?"Parked — apron not verified":"Checking stable parking state...");
        doorStatus.Text=ManualFrontDoor ? (frontDoorConfirmed.Checked ? "Pilot-confirmed (not IPC verified)" : "Manual confirmation required ("+s.Aircraft.ApprovedModel+")") : s.ExitOneOpen switch {true=>"OPEN (mapping must be confirmed)",false=>"CLOSED / not mapped",null=>"Unavailable"};
        if(block!=null)apronConfirmed.Checked=false;
        if(block!=null||(!ManualFrontDoor&&s.ExitOneOpen!=true))frontDoorConfirmed.Checked=false;
    }
    private void ResetParking(){last=null;parkedSamples=0;apronConfirmed.Checked=false;frontDoorConfirmed.Checked=false;doorStatus.Text="Unavailable";aircraftStatus.Text="Unknown aircraft — not approved";aircraftStatus.ForeColor=Color.FromArgb(174,43,45);parkStatus.Text="Waiting for fresh simulator data.";engineStatus.Text=brakeStatus.Text="—";}
    private void Connect(bool manual){
        if(reader.Connected||closing)return;
        nextProbe=DateTimeOffset.UtcNow.AddSeconds(5);
        var detected=SimulatorDetection.Detect();
        if(detected.Ambiguous){simStatus.Text="Multiple simulators — close others";RefreshControls();return;}
        if(!detected.Found&&!manual){simStatus.Text="Waiting for simulator...";RefreshControls();return;}
        simStatus.Text=detected.Found?detected.Label+" • waiting for IPC":"Checking IPC...";
        try{
            reader.Connect(detected.Found?detected.InterfaceName:"Unknown");
            // A working connection must deliver a valid sample before it is shown as connected.
            UpdateParking(reader.Read());
            ipcName=detected.Found?detected.InterfaceName:"Unknown";
            simName=detected.Found?detected.Label+" / "+detected.InterfaceName:"IPC (simulator unidentified)";
            simStatus.Text=simName+" • Connected";
            footer.Text="Simulator IPC connected";
            Log("IPC connection opened: "+simName);
        }catch(Exception ex){
            try{reader.Dispose();}catch{}
            ResetParking();
            simStatus.Text=detected.Found?detected.Label+" • waiting for "+detected.InterfaceName:"IPC unavailable";
            footer.Text="Waiting for simulator IPC";
            if(manual)Log("IPC connection failed: "+ex.Message);
        }
        RefreshControls();
    }
    private async Task Start(){
        if(!start.Enabled||booking==null)return;
        noticeText=null; noticeError=false; var expected=booking;var expectedAircraft=last?.Aircraft.Key;busy=true;RefreshControls();
        try{
            // Recheck the actual server reservation immediately before creating a log.
            var current=await api.BookingAsync();
            if(current!=expected){booking=null;apronConfirmed.Checked=false;bookingLabel.Text="Booking changed. Load booking again.";Log(bookingLabel.Text);return;}
            if(!reader.Connected)return;
            var fresh=reader.Read();UpdateParking(fresh);
            if(!ParkedReady||FlightRules.ParkingBlock(fresh,apronConfirmed.Checked)!=null||DoorBlock!=null||!BookingMatchesAircraft||!apronConfirmed.Checked||flightType.SelectedIndex!=0||fresh.Aircraft.Key!=expectedAircraft)return;
            quality=new QualityRules();sessionKey=Guid.NewGuid().ToString("N");
            var reply=await api.FlightAsync("start",sessionKey,expected.Id,Payload(fresh,true,true));
            if(reply.State!="active")throw new InvalidOperationException("Server did not open a flight session.");
            if(!reader.Connected)throw new InvalidOperationException("Simulator disconnected during start.");
            var afterStart=reader.Read();
            if(afterStart.Quality.Slew==1||PositionJump(fresh,afterStart)){CancelSession("slew");return;}
            if(afterStart.Quality.SimRate is >256){EvaluateQuality(afterStart);CancelSession("sim-rate");return;}
            if(FlightRules.ParkingBlock(afterStart,apronConfirmed.Checked)!=null||!apronConfirmed.Checked||FlightRules.StartDoorBlock(afterStart.ExitOneOpen,frontDoorConfirmed.Checked,FlightRules.UsesManualFrontDoor(afterStart.Aircraft))!=null||afterStart.Aircraft.Key!=expectedAircraft)throw new InvalidOperationException("Parking state changed during start.");
            string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PegasusFDR","Recordings");Directory.CreateDirectory(dir);
            file=Path.Combine(dir,$"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.jsonl");writer=new StreamWriter(file,false){AutoFlush=true};
            writer.WriteLine(JsonSerializer.Serialize(new {kind="start",utc=DateTimeOffset.UtcNow,booking,simName,mode="online-beta",apronConfirmedByPilot=true,frontDoorConfirmedByPilot=true,frontDoorMappingConfirmedByPilot=!FlightRules.UsesManualFrontDoor(fresh.Aircraft),frontDoorVerification=FlightRules.UsesManualFrontDoor(fresh.Aircraft)?"pilot-manual":"ipc-exit1-and-pilot",parkingBrakeVerification=FlightRules.UsesManualParkingBrake(fresh.Aircraft)?"pilot-manual":"ipc",parkingSample=fresh}));
            quality=new QualityRules();qualityContext=new QualityContext();latestPenalty.Text="No penalties recorded.";latestPenalty.ForeColor=Green;qualityLog.Clear();qualityLog.AppendText("Initial score: 5.00 / 5.00 (provisional)"+Environment.NewLine);
            recordingAircraftKey=fresh.Aircraft.Key;seenAir=false;landed=false;airborneSamples=0;airTime=TimeSpan.Zero;clock.Restart();lastTick=0;apronConfirmed.Checked=false;frontDoorConfirmed.Checked=false;Log("Server flight session started.");footer.Text="Recording • Live Map";liveLink.Text="LIVE MAP · CONNECTING";liveLink.ForeColor=Amber;nextSend=DateTimeOffset.UtcNow;EvaluateQuality(fresh);
        }catch(Exception ex){if(sessionKey!=null)CancelSession("interrupted");writer?.Dispose();writer=null;booking=null;apronConfirmed.Checked=false;bookingLabel.Text="Start failed. Reload booking.";noticeText="START FAILED: "+ex.Message;noticeError=true;Log(ex.Message);}
        finally{busy=false;RefreshControls();}
    }
    private void Tick(){
        if(pendingAbort!=null&&!sending&&DateTimeOffset.UtcNow>=nextSend){nextSend=DateTimeOffset.UtcNow.AddSeconds(5);_ = SendAbort();}
        // Keep the submitted snapshot unchanged when a finish reply was lost.
        if(finishPayload!=null){RefreshControls();return;}
        if(!busy&&writer==null&&flightType.SelectedIndex==0&&DateTimeOffset.UtcNow>=nextBookingCheck){_ = LoadBooking(true);}
        if(!reader.Connected){if(DateTimeOffset.UtcNow>=nextProbe)Connect(false);RefreshControls();return;}
        try{
            var previous=last;var s=reader.Read();speed.Text=$"{s.GroundSpeedKt:0} kt";altitude.Text=$"{s.AltitudeFt:0} ft";vs.Text=$"{s.VerticalSpeedFpm:0} fpm";
            if(writer!=null&&(s.Quality.Slew==1||PositionJump(previous,s)))CancelSession("slew");
            if(writer!=null&&(!s.Aircraft.Approved||s.Aircraft.Key!=recordingAircraftKey)){
                Log("Aircraft changed or approval lost. Recording interrupted.");
                CancelSession("interrupted");ResetParking();footer.Text="Aircraft changed — recording interrupted";
            }
            if(writer!=null){
                long now=clock.ElapsedMilliseconds;
                if(previous is {OnGround:false}&&!s.OnGround&&previous.Quality.Paused!=true&&s.Quality.Paused!=true&&s.ParkingDataValid)airTime+=TimeSpan.FromMilliseconds(Math.Min(2000,now-lastTick));lastTick=now;
                airborneSamples=s.OnGround||!s.ParkingDataValid||s.Quality.Paused==true?0:Math.Min(3,airborneSamples+1);
                if(airborneSamples>=3&&!seenAir){seenAir=true;Log("Airborne state detected.");}
                if(!s.OnGround){landed=false;apronConfirmed.Checked=false;}
                if(seenAir&&previous is {OnGround:false}&&s.OnGround&&s.ParkingDataValid&&s.Quality.Paused!=true){landed=true;Log("Ground contact detected (not a validated landing rate).");}
                phase.Text=s.OnGround?(seenAir?"Ground after airborne":"On ground"):"Airborne";
                if(PositionJump(previous,s))s=s with {Quality=s.Quality with {Teleport=true}};
                EvaluateQuality(s);if(writer!=null&&DateTimeOffset.UtcNow>=nextSend)_=SendTelemetry(s);writer?.WriteLine(JsonSerializer.Serialize(new{kind="sample",sample=s}));elapsed.Text=clock.Elapsed.ToString(@"hh\:mm\:ss");airborne.Text=airTime.ToString(@"hh\:mm\:ss");
            }else {phase.Text=s.OnGround?"On ground":"Airborne";if(tabs.SelectedIndex==4)RenderDiagnostics(s,FlightRules.ForQuality(s));}
            UpdateParking(s);
        }catch(Exception ex){Log("Recording interrupted: "+ex.Message);CancelSession("interrupted");try{reader.Dispose();}catch{}ResetParking();speed.Text=altitude.Text=vs.Text=phase.Text="—";simStatus.Text="Disconnected";footer.Text="Connection lost — automatic retry";nextProbe=DateTimeOffset.UtcNow.AddSeconds(5);}
        RefreshControls();
    }
    private async Task End(){
        if(!end.Enabled||writer==null||sessionKey==null||booking==null)return;
        noticeText=null;noticeError=false;busy=true;RefreshControls();
        try{
            if(finishPayload==null){
                var previous=last;var fresh=reader.Read();if(PositionJump(previous,fresh))fresh=fresh with {Quality=fresh.Quality with {Teleport=true}};UpdateParking(fresh);
                if(fresh.Quality.Slew==1||fresh.Quality.Teleport==true){CancelSession("slew");return;}
                if(!fresh.Aircraft.Approved||fresh.Aircraft.Key!=recordingAircraftKey){CancelSession("interrupted");return;}
                EvaluateQuality(fresh);if(writer==null||sessionKey==null)return;
                if(!ParkedReady||!apronConfirmed.Checked||FlightRules.ParkingBlock(fresh,apronConfirmed.Checked)!=null)return;
                writer.WriteLine(JsonSerializer.Serialize(new {kind="finish-confirmation",utc=DateTimeOffset.UtcNow,parkingBrakeVerification=FlightRules.UsesManualParkingBrake(fresh.Aircraft)?"pilot-manual":"ipc",parkingSample=fresh}));
                finishPayload=Payload(fresh,true);
            }
            var reply=await api.FlightAsync("finish",sessionKey,booking.Id,finishPayload);
            if(reply.State=="closed"&&reply.ReportId.HasValue){sessionKey=null;finishPayload=null;StopRecording("pirep-submitted");booking=null;apronConfirmed.Checked=false;bookingLabel.Text=$"PIREP #{reply.ReportId} submitted";footer.Text=bookingLabel.Text;noticeText=$"PIREP #{reply.ReportId} submitted successfully.";noticeError=false;nextBookingCheck=DateTimeOffset.UtcNow.AddSeconds(30);}
            else if(reply.State=="aborted"){sessionKey=null;CancelSession(AbortResult(reply.Result));}
            else throw new InvalidOperationException("PIREP not confirmed.");
        }catch(ApiRejectedException ex) when(ex.Status==409){finishPayload=null;Log("End Flight rejected: "+ex.Message);footer.Text=ex.Message;noticeText="END FLIGHT REJECTED: "+ex.Message;noticeError=true;}
        catch(Exception ex){Log("PIREP not confirmed: "+ex.Message);footer.Text="End Flight: retry to confirm report";noticeText="PIREP not confirmed. Retry End Flight. "+ex.Message;noticeError=true;}
        finally{busy=false;RefreshControls();}
    }
    private void EvaluateQuality(Sample sample){
        if(quality==null)return;
        var observation=qualityContext.Enrich(FlightRules.ForQuality(sample));
        foreach(var item in quality.Observe(observation)){
            string text=$"{item.Utc:HH:mm:ss} UTC | {(item.Deduction>0?"-"+item.Deduction.ToString("0.00",CultureInfo.InvariantCulture):"REVIEW")} | {item.Detail}";
            qualityLog.AppendText(text+Environment.NewLine);Log(text);
            latestPenalty.Text=$"LAST PENALTY: {item.Detail}  -{item.Deduction:0.00}";latestPenalty.ForeColor=Color.Firebrick;
            writer?.WriteLine(JsonSerializer.Serialize(new{kind="quality-event",item}));
        }
        liveQualityScore.Text=qualityScore.Text=quality.Score.ToString("0.00",CultureInfo.InvariantCulture)+" / 5.00 (provisional)";
        qualityCoverage.Text=quality.Coverage;
        for(int i=0;i<QualityRules.Catalog.Length;i++){
            var code=QualityRules.Catalog[i].Code;
            ruleList.Items[i].SubItems[3].Text=quality.Events.Any(e=>e.Code==code)?"Flagged (provisional)":quality.Observed(code)?"Observed (provisional)":"Not observed";
        }
        if(tabs.SelectedIndex==4)RenderDiagnostics(sample,observation);
        if(quality.Cancelled && writer!=null)CancelSession(quality.Events.Any(e=>e.Code=="SIM_RATE")?"sim-rate":"slew");
    }
    private void RenderDiagnostics(Sample sample,QualitySample observation){
        var d=observation.Data;
        string F(object? value)=>value==null?"Unavailable":value is double n?n.ToString("0.00",CultureInfo.InvariantCulture):value.ToString()??"Unavailable";
        var lines=new List<string>{"SIMULATOR QUALITY DIAGNOSTICS (simulation only)","IPC: "+ipcName,"Aircraft: "+(sample.Aircraft.ApprovedModel??"Unknown"),"Sample UTC: "+sample.Utc.ToString("O"),"Readings are candidates; a value is not proof of add-on compatibility.","",$"Ground: {sample.OnGround} | Speed kt: {F(sample.GroundSpeedKt)} | Brake IPC candidate: {sample.ParkingBrake} | IPC 0x0BC8 raw: {F(sample.ParkingBrakeRaw)} | Brake verified for scoring: {observation.BrakeVerified}",$"Taxi estimate: {F(d.Taxi)} | Turning: {F(d.Turning)} | Heading: {F(d.Heading)}",$"N1 max %: {F(d.MaxN1)} | Engine running: {F(d.EngineRunning)}",$"Exit 1 raw: {F(sample.ExitOneOpen)} | Door evaluated: {F(d.DoorOpen)}",$"IAS kt: {F(d.Ias)} | Altitude ft: {F(d.Altitude)} | AGL ft: {F(d.HeightAgl)}",$"Bank: {F(d.Bank)} | Pitch: {F(d.Pitch)} | G: {F(d.G)}",$"Overspeed: {F(d.Overspeed)} | Stall: {F(d.Stall)} | Flap/Gear: {F(d.FlapGearLimitExceeded)}",$"Beacon: {F(d.Beacon)} | Landing: {F(d.LandingLights)} | Strobe: {F(d.Strobe)}",$"Approach estimate: {F(d.Approach)} | VS fpm: {F(d.VerticalSpeed)}",$"Held touchdown fpm: {F(d.RawTouchdownFpm)} | Held touchdown G: {F(d.RawTouchdownG)}",$"Touchdown event fpm: {F(d.TouchdownFpm)} | G: {F(d.TouchdownG)}",$"Reverser: {F(d.Reverser)} | Fuel lb: {F(d.FuelPounds)} | Fuel added: {F(d.FuelAddedInAir)}",$"Slew: {F(d.Slew)} | Rate raw: {F(d.SimRate)} | Paused: {F(d.Paused)}","", "QNH / runway geometry: not implemented; no deduction.", "Custom cockpit profiles: brake/door pilot attestation; unverified cockpit channels are excluded from deductions.", $"RAW cockpit candidates: door={F(sample.Quality.DoorOpen)} beacon={F(sample.Quality.Beacon)} landing={F(sample.Quality.LandingLights)} strobe={F(sample.Quality.Strobe)} N1={F(sample.Quality.MaxN1)} G={F(sample.Quality.G)} flap/gear={F(sample.Quality.FlapGearLimitExceeded)} reverse={F(sample.Quality.Reverser)} fuel={F(sample.Quality.FuelPounds)} stall={F(sample.Quality.Stall)} overspeed={F(sample.Quality.Overspeed)}", "Wrong arrival: server rejects finish at incorrect airport.", "", "RULE COVERAGE (current recording)"};
        foreach(var rule in QualityRules.Catalog)lines.Add(rule.Code+": "+(quality?.Events.Any(e=>e.Code==rule.Code)==true?"FLAGGED":quality?.Observed(rule.Code)==true?"OBSERVED":"NOT OBSERVED"));
        // Preserve the scroll position as far as possible while viewing live diagnostics.
        int selection=Math.Min(diagnostics.SelectionStart,diagnostics.TextLength);diagnostics.Text=string.Join(Environment.NewLine,lines);diagnostics.SelectionStart=Math.Min(selection,diagnostics.TextLength);
    }
    private void StopRecording(string result){
        if(writer==null)return;clock.Stop();
        try{
            writer.WriteLine(JsonSerializer.Serialize(new {kind="end",utc=DateTimeOffset.UtcNow,result,recordingSeconds=clock.Elapsed.TotalSeconds,airborneSeconds=airTime.TotalSeconds,
                quality=quality==null?null:new {score=quality.Score,scale=5,provisional=true,completed=result=="pirep-submitted",events=quality.Events,coverage=quality.Coverage,notEvaluated=quality.NotEvaluated,cancelled=quality.Cancelled}}));
        }catch(Exception ex){Log("Write failed: "+ex.Message);}finally{try{writer.Dispose();}catch{}writer=null;recordingAircraftKey=null;}
        if(quality!=null)qualityLog.AppendText($"Recording {result} | Score: {quality.Score:0.00}/5.00"+Environment.NewLine);
        Log("Recording closed: "+result+" • "+file);
    }
    private async void OnClosing(object? sender,FormClosingEventArgs e){if(closing)return;e.Cancel=true;if(busy||sending){footer.Text="Server request in progress.";return;}if(writer!=null&&MessageBox.Show("Stop and save the local recording?","Pegasus ACARS",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;timer.Stop();if(sessionKey!=null)CancelSession("interrupted");if(pendingAbort!=null){while(sending)await Task.Delay(100);await SendAbort();}try{reader.Dispose();}catch{}try{await api.LogoutAsync();}catch{}closing=true;Close();}
}

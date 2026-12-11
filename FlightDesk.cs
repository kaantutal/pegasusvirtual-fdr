namespace PegasusFDR;

// The desk is only presentation: recorder state, API calls and eligibility stay in FlightForm.
internal sealed partial class FlightForm
{
    private static readonly Color Green = Color.FromArgb(22,112,72), Amber = Color.FromArgb(158,97,0);
    private TabControl tabs = null!;
    private TabPage flightPage = null!;
    private Panel setupDesk = null!, activeDesk = null!;
    private Label setupTitle = null!, activeTitle = null!, activeRoute = null!, setupMessage = null!, activeMessage = null!, setupAlert = null!, activeAlert = null!;
    private readonly Label liveLink = Theme.Label("LIVE MAP · CONNECTING",true);
    private readonly CheckBox arrivalConfirmed = new(){Text="I confirm arrival at a terminal / apron stand (simulation)",AutoSize=true};
    private bool deskRecording, syncingConfirmation;
    private string? noticeText;
    private bool noticeError;

    private static Label DeskText(string text, float size=10, bool bold=false) => new(){Text=text,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),ForeColor=Theme.Ink,AutoSize=true,Margin=new Padding(0,4,0,4)};
    private static Label Mirror(Label source, float size=10, bool bold=false){
        var target=DeskText(source.Text,size,bold);target.ForeColor=source.ForeColor;
        source.TextChanged+=(_,_)=>target.Text=source.Text;
        source.ForeColorChanged+=(_,_)=>target.ForeColor=source.ForeColor;
        return target;
    }
    private static FlowLayoutPanel Vertical(bool scroll=false) => new(){Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=scroll,Padding=new Padding(10),BackColor=Theme.Paper};
    private static TableLayoutPanel Card(string title){
        var card=new TableLayoutPanel{ColumnCount=1,RowCount=0,Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,BackColor=Color.White,Padding=new Padding(14),Margin=new Padding(0,0,0,10),CellBorderStyle=TableLayoutPanelCellBorderStyle.None};
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        var header=DeskText(title,10,true);header.ForeColor=Theme.Navy;AddRow(card,header);return card;
    }
    private static void AddRow(TableLayoutPanel table,Control control){int r=table.RowCount++;table.RowStyles.Add(new RowStyle(SizeType.AutoSize));table.Controls.Add(control,0,r);control.Anchor=AnchorStyles.Left|AnchorStyles.Right;}
    private static FlowLayoutPanel Buttons(params Control[] controls){var row=new FlowLayoutPanel{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=true,Dock=DockStyle.Top,Margin=new Padding(0,4,0,0)};row.Controls.AddRange(controls);return row;}
    private static TableLayoutPanel DeskGrid(int columns){var grid=new TableLayoutPanel{ColumnCount=columns,RowCount=0,Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Margin=new Padding(0)};for(int i=0;i<columns;i++)grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/columns));return grid;}
    private static void Metric(TableLayoutPanel grid,int i,string caption,Label source){
        int col=i%grid.ColumnCount,row=i/grid.ColumnCount;
        if(row>=grid.RowCount){grid.RowCount=row+1;grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));}
        var block=new TableLayoutPanel{ColumnCount=1,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Dock=DockStyle.Fill,BackColor=Theme.Paper,Margin=new Padding(3),Padding=new Padding(10)};
        var name=DeskText(caption,9,true);name.ForeColor=Theme.Navy;AddRow(block,name);var value=Mirror(source,caption=="ENGINE STATUS"||caption=="FLIGHT PHASE"?12:16,true);AddRow(block,value);block.SizeChanged+=(_,_)=>value.MaximumSize=new Size(Math.Max(90,block.ClientSize.Width-20),0);grid.Controls.Add(block,col,row);
    }
    private static TableLayoutPanel DeskShell(Panel host,Control head,Control body,Control actions){
        var shell=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Margin=new Padding(0),Padding=new Padding(0),BackColor=Theme.Paper};
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));shell.RowStyles.Add(new RowStyle(SizeType.Percent,100));shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        head.Dock=DockStyle.Fill;body.Dock=DockStyle.Fill;actions.Dock=DockStyle.Fill;
        shell.Controls.Add(head,0,0);shell.Controls.Add(body,0,1);shell.Controls.Add(actions,0,2);host.Controls.Add(shell);return shell;
    }
    private static TableLayoutPanel Banner(out Label title,out Label subtitle,out Label alert){
        var box=new TableLayoutPanel{ColumnCount=1,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Padding=new Padding(14,8,14,8),BackColor=Theme.Navy,Margin=new Padding(0,0,0,6)};
        box.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));title=DeskText("",19,true);title.ForeColor=Color.White;subtitle=DeskText("",10);subtitle.ForeColor=Color.FromArgb(224,229,234);alert=DeskText("",10,true);alert.ForeColor=Color.White;alert.Visible=false;
        AddRow(box,title);AddRow(box,subtitle);AddRow(box,alert);
        var subtitleLabel=subtitle;var alertLabel=alert;
        box.SizeChanged+=(_,_)=>{int width=Math.Max(200,box.ClientSize.Width-32);subtitleLabel.MaximumSize=new Size(width,0);alertLabel.MaximumSize=new Size(width,0);};return box;
    }
    private static void AddCard(FlowLayoutPanel host,TableLayoutPanel card){host.Controls.Add(card);void ResizeCard()=>card.Width=Math.Max(300,host.ClientSize.Width-40);host.SizeChanged+=(_,_)=>ResizeCard();ResizeCard();}

    private void BuildFlightDesk(){
        setupDesk=new Panel{Dock=DockStyle.Fill};activeDesk=new Panel{Dock=DockStyle.Fill,Visible=false};flightPage.Controls.Add(setupDesk);flightPage.Controls.Add(activeDesk);
        var setupHead=Banner(out setupTitle,out var setupSubtitle,out setupAlert);setupSubtitle.Text=pilot.Pid+"  ·  "+pilot.Name+"  /  FLIGHT PREPARATION";
        var setupBody=Vertical(true);
        var bookingCard=Card("01  /  RESERVATION");flightType.Items.AddRange(new object[]{"Scheduled Flight","Event Flight (planned)","Assignment Flight (planned)"});flightType.SelectedIndex=0;flightType.Width=250;AddRow(bookingCard,Buttons(flightType,load));bookingLabel.Font=new Font("Segoe UI",13,FontStyle.Bold);AddRow(bookingCard,bookingLabel);AddCard(setupBody,bookingCard);
        var connectionCard=Card("02  /  SIMULATOR & AIRCRAFT");AddRow(connectionCard,simStatus);AddRow(connectionCard,aircraftStatus);AddRow(connectionCard,Buttons(connect));AddCard(setupBody,connectionCard);
        var checks=Card("03  /  PARKING CHECKS");var cg=DeskGrid(2);Metric(cg,0,"ENGINE STATUS",engineStatus);Metric(cg,1,"PARKING BRAKE",brakeStatus);AddRow(checks,cg);AddRow(checks,doorStatus);AddRow(checks,parkStatus);AddCard(setupBody,checks);
        var prepActions=Card("04  /  CONFIRM & START");prepActions.Margin=new Padding(0);setupMessage=DeskText("",11,true);AddRow(prepActions,setupMessage);AddRow(prepActions,apronConfirmed);AddRow(prepActions,frontDoorConfirmed);start.MinimumSize=new Size(180,42);AddRow(prepActions,Buttons(start));
        prepActions.SizeChanged+=(_,_)=>{int w=Math.Max(200,prepActions.ClientSize.Width-32);setupMessage.MaximumSize=new Size(w,0);apronConfirmed.MaximumSize=new Size(w,0);frontDoorConfirmed.MaximumSize=new Size(w,0);};
        DeskShell(setupDesk,setupHead,setupBody,prepActions);

        var activeHead=Banner(out activeTitle,out activeRoute,out activeAlert);
        var activeBody=Vertical(true);var flightCard=Card("LIVE FLIGHT  /  TELEMETRY");AddRow(flightCard,liveLink);AddRow(flightCard,Mirror(simStatus));var grid=DeskGrid(3);Metric(grid,0,"FLIGHT PHASE",phase);Metric(grid,1,"BLOCK TIME",elapsed);Metric(grid,2,"AIRBORNE TIME",airborne);Metric(grid,3,"GROUND SPEED",speed);Metric(grid,4,"ALTITUDE",altitude);Metric(grid,5,"VERTICAL SPEED",vs);AddRow(flightCard,grid);AddCard(activeBody,flightCard);
        var qualityCard=Card("FLIGHT EVALUATION  /  PROVISIONAL");AddRow(qualityCard,Mirror(liveQualityScore,18,true));AddRow(qualityCard,Mirror(latestPenalty,11,true));var evalButton=Theme.Button("Flight evaluation");evalButton.Click+=(_,_)=>tabs.SelectedIndex=2;var logButton=Theme.Button("Flight log");logButton.Click+=(_,_)=>tabs.SelectedIndex=1;var diagButton=Theme.Button("Diagnostics");diagButton.Click+=(_,_)=>tabs.SelectedIndex=4;AddRow(qualityCard,Buttons(evalButton,logButton,diagButton));AddCard(activeBody,qualityCard);
        var arrivalActions=Card("ARRIVAL  /  END FLIGHT");arrivalActions.Margin=new Padding(0);activeMessage=DeskText("",11,true);AddRow(arrivalActions,activeMessage);AddRow(arrivalActions,arrivalConfirmed);end.MinimumSize=new Size(180,42);AddRow(arrivalActions,Buttons(end));
        arrivalActions.SizeChanged+=(_,_)=>{int w=Math.Max(200,arrivalActions.ClientSize.Width-32);activeMessage.MaximumSize=new Size(w,0);arrivalConfirmed.MaximumSize=new Size(w,0);};
        DeskShell(activeDesk,activeHead,activeBody,arrivalActions);
        arrivalConfirmed.CheckedChanged+=(_,_)=>{if(!syncingConfirmation)apronConfirmed.Checked=arrivalConfirmed.Checked;};
        // A hidden copy retains the existing recorder status logic as its source of truth.
        recorderStatus.TextChanged+=(_,_)=>{setupMessage.Text=recorderStatus.Text;activeMessage.Text=recorderStatus.Text;};
    }
    private void RenderFlightDesk(bool recording){
        if(setupDesk==null)return;
        if(recording!=deskRecording){deskRecording=recording;setupDesk.Visible=!recording;activeDesk.Visible=recording;if(recording)activeDesk.BringToFront();else setupDesk.BringToFront();flightPage.Text=recording?"Active flight":"Flight desk";tabs.SelectedTab=flightPage;}
        setupTitle.Text=noticeText!=null&&!noticeError?"FLIGHT COMPLETED":busy?"CHECKING FLIGHT":start.Enabled?"READY TO START":"PREFLIGHT";
        activeTitle.Text=finishPayload!=null?"REPORT CONFIRMATION PENDING":busy?"SUBMITTING FLIGHT":end.Enabled?"READY TO END FLIGHT":"●  FLIGHT STARTED";
        activeRoute.Text=booking==null?"":$"{booking.FlightNumber}  |  {booking.Departure}  →  {booking.Arrival}  |  {booking.Registration} / {booking.AircraftType}";
        setupMessage.Text=pendingAbort!=null?"Waiting for server abort confirmation. Please wait before starting another flight.":recorderStatus.Text;activeMessage.Text=finishPayload!=null?"Report not confirmed yet. Retry End Flight when available.":recorderStatus.Text;
        setupMessage.ForeColor=start.Enabled?Green:Amber;activeMessage.ForeColor=end.Enabled?Green:Theme.Navy;
        arrivalConfirmed.Text=ManualParkingBrake?"I confirm arrival at terminal / apron stand AND parking brake SET (simulation)":"I confirm arrival at a terminal / apron stand (simulation)";
        syncingConfirmation=true;try{arrivalConfirmed.Checked=apronConfirmed.Checked;arrivalConfirmed.Enabled=apronConfirmed.Enabled;}finally{syncingConfirmation=false;}
        foreach(var alert in new[]{setupAlert,activeAlert}){alert.Text=noticeText??"";alert.ForeColor=noticeError?Color.FromArgb(255,195,190):Color.FromArgb(170,245,200);alert.Visible=!string.IsNullOrEmpty(noticeText);}
    }
}

<?php
declare(strict_types=1);
// Simulator telemetry from an authenticated desktop client is not tamper-proof.
function acars_distance(float $a,float $b,float $c,float $d):float {
 $x=sin(deg2rad($c-$a)/2)**2+cos(deg2rad($a))*cos(deg2rad($c))*sin(deg2rad($d-$b)/2)**2;
 return 3440.065*2*asin(sqrt(min(1,max(0,$x))));
}
function acars_num(array $s,string $k,float $min,float $max):float {
 $v=$s[$k]??null;if((!is_int($v)&&!is_float($v))||!is_finite((float)$v)||$v<$min||$v>$max)bad('Invalid simulator telemetry: '.$k);return (float)$v;
}
function acars_bool(array $s,string $k):bool {if(!is_bool($s[$k]??null))bad('Missing simulator telemetry: '.$k);return $s[$k];}
function acars_sample(array $body):array {
 $s=$body['sample']??null;if(!is_array($s))bad('Missing simulator telemetry.');
 $out=['lat'=>acars_num($s,'lat',-90,90),'lon'=>acars_num($s,'lon',-180,180),'alt'=>acars_num($s,'alt',-2000,65000),'speed'=>acars_num($s,'speed',0,1500)];
 if(abs($out['lat'])<0.000001&&abs($out['lon'])<0.000001)bad('Position unavailable.');
 foreach(['ground','brake','enginesOff','parkValid','door','stand','slew'] as $k)$out[$k]=acars_bool($s,$k);
 $out['model']=fdr_text($s,'model',80);$out['type']=fdr_text($s,'type',8);$out['ipc']=fdr_text($s,'ipc',12);
 $allowed=['XPUIPC'=>['ToLiss A320neo'=>'A20N','ToLiss A320ceo'=>'A320','ToLiss A321neo'=>'A21N','Zibo 737-800'=>'B738','LevelUp 737-800'=>'B738'],'FSUIPC'=>['PMDG 737-800'=>'B738','Fenix A320'=>'A320','FSLabs A321neo'=>'A21N']];
 if(($allowed[$out['ipc']][$out['model']]??null)!==$out['type'])bad('Aircraft not approved.');
 $out['events']=$s['events']??[];if(!is_array($out['events'])||count($out['events'])>21)bad('Invalid penalty events.');
 foreach($out['events'] as $v)if(!is_string($v)||!array_key_exists($v,acars_penalties()))bad('Unknown penalty rule.');
 return $out;
}
function acars_penalties():array {return ['TAXI_SPEED'=>50,'TAXI_POWER'=>50,'PARK_BRAKE'=>50,'DOOR'=>80,'LOW_ALT_SPEED'=>60,'OVERSPEED_STALL'=>150,'ATTITUDE'=>80,'G_FORCE'=>100,'FLAP_GEAR'=>80,'BEACON'=>30,'LANDING_LIGHT'=>30,'STROBE'=>30,'ALTIMETER'=>50,'UNSTABLE_APPROACH'=>80,'HARD_LANDING'=>150,'EARLY_REVERSE'=>100,'OFF_RUNWAY'=>200,'FUEL'=>200,'SLEW'=>1000,'SIM_RATE'=>1000,'WRONG_ARRIVAL'=>200];}
function acars_score(array $events):int { $p=acars_penalties();return max(0,1000-array_sum(array_map(fn($v)=>$p[$v]??0,array_unique($events)))); }
function acars_parked(array $s,bool $start):bool {return $s['ground']&&$s['brake']&&$s['enginesOff']&&$s['parkValid']&&$s['speed']<=0.5&&$s['stand']&&(!$start||$s['door'])&&!$s['slew'];}
function acars_near(array $s,array $b,string $prefix):bool {return is_numeric($b[$prefix.'lat'])&&is_numeric($b[$prefix.'lon'])&&acars_distance($s['lat'],$s['lon'],(float)$b[$prefix.'lat'],(float)$b[$prefix.'lon'])<=8;}
function acars_close(array $r,string $reason):void {
 q("UPDATE acars_sessions SET status='aborted',phase=?,updated_at=UTC_TIMESTAMP() WHERE id=? AND status='active'",[in_array($reason,['slew','sim-rate'],true)?'Disqualified':'Aborted',$r['id']]);
 if(in_array($reason,['slew','sim-rate'],true)){
  $events=array_values(array_unique(array_merge(json_decode($r['penalties']??'[]',true,8,JSON_THROW_ON_ERROR),[$reason==='sim-rate'?'SIM_RATE':'SLEW'])));
  q('UPDATE acars_flight_details SET result=?,ended_at=UTC_TIMESTAMP(),penalties=? WHERE session_id=?',[$reason,json_encode($events,JSON_THROW_ON_ERROR),$r['id']]);
 }else q('UPDATE acars_flight_details SET result=?,ended_at=UTC_TIMESTAMP() WHERE session_id=?',[$reason,$r['id']]);
 q("UPDATE bookings SET status='cancelled' WHERE id=? AND status='booked'",[$r['booking_id']]);
}
function acars_expire():int { $n=0;tx(function()use(&$n){ops_lock();foreach(rows("SELECT s.id,s.booking_id FROM acars_sessions s JOIN acars_flight_details x ON x.session_id=s.id WHERE s.status='active' AND s.updated_at<DATE_SUB(UTC_TIMESTAMP(),INTERVAL 2 MINUTE) FOR UPDATE") as $r){acars_close($r,'timeout');$n++;}});return $n; }
function acars_booking_row(int $id,int $pid):?array {
 return one("SELECT b.*,ba.fleet_id,ac.icao_type,ac.active fleet_active,f.departure_id,f.arrival_id,d.latitude dlat,d.longitude dlon,a.latitude alat,a.longitude alon FROM bookings b JOIN booking_aircraft ba ON ba.booking_id=b.id JOIN fleet ac ON ac.id=ba.fleet_id JOIN flights f ON f.id=b.flight_id JOIN airports d ON d.id=f.departure_id JOIN airports a ON a.id=f.arrival_id WHERE b.id=? AND b.pilot_id=? FOR UPDATE",[$id,$pid]);
}
function acars_action(string $action,array $body,int $pid):never {
 $key=fdr_text($body,'session',64);if(!preg_match('/^[a-f0-9]{32}$/D',$key))bad('Invalid flight identifier.');
 $s=$action==='abort'?null:acars_sample($body);
 $result=[];
 tx(function()use($action,$body,$pid,$key,$s,&$result){
  ops_lock();$pilot=one('SELECT status,fleet_family FROM pilots WHERE id=? FOR UPDATE',[$pid]);if(!$pilot||$pilot['status']!=='active')bad('Pilot not active.');
  $r=one('SELECT s.*,x.started_at,x.takeoff_at,x.landing_at,x.air_samples,x.penalties,x.result,x.model,x.ipc,x.ended_at,x.report_id,TIMESTAMPDIFF(SECOND,s.updated_at,UTC_TIMESTAMP()) age FROM acars_sessions s JOIN acars_flight_details x ON x.session_id=s.id WHERE s.external_id=? AND s.pilot_id=? FOR UPDATE',[$key,$pid]);
  if($action==='start'){
   if($r){$result=['state'=>$r['status'],'result'=>$r['result']];return;}
   $id=$body['bookingId']??0;if(!is_int($id)||$id<1)bad('Invalid booking.');
   $b=acars_booking_row($id,$pid);if(!$b||$b['status']!=='booked'||!$b['fleet_active']||$b['icao_type']!==$s['type'])bad('Booking or aircraft mismatch.');
   if(!pilot_fleet_allows($pilot['fleet_family'],$b['icao_type']))bad('Aircraft outside assigned fleet.');
   if(!acars_parked($s,true)||!acars_near($s,$b,'d'))bad('Start requires confirmed stand, open front door, parked engines off and departure airport coordinates.');
   if(one("SELECT id FROM acars_sessions WHERE booking_id=? AND status='active' FOR UPDATE",[$id]))bad('An active session already exists.');
   if(!ops_base_id())bad('Base airport must be configured.');
   ops_initialize(ops_base());
   q("INSERT INTO acars_sessions(pilot_id,booking_id,external_id,phase,latitude,longitude,altitude_ft,ground_speed_kt) VALUES (?,?,?,'Boarding',?,?,?,?)",[$pid,$id,$key,$s['lat'],$s['lon'],(int)$s['alt'],(int)$s['speed']]);$sid=db()->lastInsertId();
   q('INSERT INTO acars_flight_details(session_id,booking_id,model,ipc,started_at,penalties) VALUES (?,?,?,?,UTC_TIMESTAMP(),?)',[$sid,$id,$s['model'],$s['ipc'],'[]']);$result=['state'=>'active'];return;
  }
  if(!$r){if($action==='abort'){$result=['state'=>'aborted'];return;}bad('Flight session not found.');}
  if($r['status']!=='active'){$result=['state'=>$r['status'],'result'=>$r['result'],'reportId'=>$r['report_id']?(int)$r['report_id']:null];return;}
  if($action==='abort'){$reason=$body['reason']??'';$reason=in_array($reason,['slew','sim-rate'],true)?$reason:'interrupted';acars_close($r,$reason);$result=['state'=>'aborted','result'=>$reason];return;}
  $b=acars_booking_row((int)$r['booking_id'],$pid);if(!$b||$b['status']!=='booked'||!$b['fleet_active']||$b['icao_type']!==$s['type']||!pilot_fleet_allows($pilot['fleet_family'],$s['type'])||$r['model']!==$s['model']||$r['ipc']!==$s['ipc']){acars_close($r,'aircraft-mismatch');$result=['state'=>'aborted','result'=>'aircraft-mismatch'];return;}
  if((int)$r['age']>120){acars_close($r,'timeout');$result=['state'=>'aborted','result'=>'timeout'];return;}
  if(in_array('SIM_RATE',$s['events'],true)){acars_close($r,'sim-rate');$result=['state'=>'aborted','result'=>'sim-rate'];return;}
  // Large displacement is a conservative simulator anomaly check, not proof of cheating.
  $distance=acars_distance((float)$r['latitude'],(float)$r['longitude'],$s['lat'],$s['lon']);
  if($s['slew']||in_array('SLEW',$s['events'],true)||$distance>max(5,((int)$r['age']+3)*1500/3600+2)){
   acars_close($r,'slew');$result=['state'=>'aborted','result'=>'slew'];return;
  }
  $events=array_values(array_unique(array_merge(json_decode($r['penalties'],true,8,JSON_THROW_ON_ERROR),$s['events'])));
  $air=(int)$r['air_samples'];$takeoff=$r['takeoff_at'];$landing=$r['landing_at'];$now=gmdate('Y-m-d H:i:s');
  if(!$s['ground']){$air++;if($air>=2&&!$takeoff)$takeoff=$now;$landing=null;}elseif($takeoff&&!$landing){$landing=$now;}elseif(!$takeoff){$air=0;}
  $phase=!$s['ground']?'Airborne':($landing?'Arrived':($s['speed']>0.5?'Taxi':'Boarding'));
  q('UPDATE acars_sessions SET phase=?,latitude=?,longitude=?,altitude_ft=?,ground_speed_kt=?,updated_at=UTC_TIMESTAMP() WHERE id=?',[$phase,$s['lat'],$s['lon'],(int)$s['alt'],(int)$s['speed'],$r['id']]);
  q('UPDATE acars_flight_details SET air_samples=?,takeoff_at=?,landing_at=?,penalties=? WHERE session_id=?',[$air,$takeoff,$landing,json_encode($events,JSON_THROW_ON_ERROR),$r['id']]);
  if($action==='telemetry'){$result=['state'=>'active'];return;}
  if(!acars_parked($s,false)||!$takeoff||!$landing||strtotime($landing)-strtotime($takeoff)<10)bad('Flight and landing must be recorded before ending.');
  if(!acars_near($s,$b,'a'))bad('Arrival position does not match booked airport. No report created.');
  $minutes=(int)ceil((strtotime($now)-strtotime($r['started_at']))/60);if($minutes<1||$minutes>1440)bad('Invalid block duration.');
  $score=acars_score($events);$points=1;$base=ops_base();
  $pos=one('SELECT * FROM aircraft_positions WHERE fleet_id=? FOR UPDATE',[$b['fleet_id']]);if(!$pos)bad('Aircraft position missing.');
  q("INSERT INTO pireps(pilot_id,flight_id,booking_id,external_id,source,status,flight_minutes,quality_score,seniority_points,reviewed_at) VALUES (?,?,?,?,'acars','accepted',?,?,?,UTC_TIMESTAMP())",[$pid,$b['flight_id'],$b['id'],$key,$minutes,$score,$points]);$report=(int)db()->lastInsertId();
  q('UPDATE pilots SET seniority=seniority+? WHERE id=?',[$points,$pid]);q('INSERT INTO seniority_history(pilot_id,delta,reason,pirep_id) VALUES (?,?,?,?)',[$pid,$points,'ACARS completed flight',$report]);
  $atBase=(int)$b['arrival_id']===$base;$owner=$atBase?null:($pos['responsible_pilot_id']??$pid);$due=$atBase?null:($pos['return_due_at']??gmdate('Y-m-d H:i:s',time()+172800));
  q('UPDATE aircraft_positions SET airport_id=?,responsible_pilot_id=?,return_due_at=?,updated_at=UTC_TIMESTAMP() WHERE fleet_id=?',[$b['arrival_id'],$owner,$due,$b['fleet_id']]);
  q("INSERT INTO aircraft_movements(fleet_id,from_airport_id,to_airport_id,pilot_id,booking_id,kind) VALUES (?,?,?,?,?,'flight')",[$b['fleet_id'],$b['departure_id'],$b['arrival_id'],$pid,$b['id']]);
  q("UPDATE bookings SET status='completed' WHERE id=?",[$b['id']]);q("UPDATE acars_sessions SET status='closed',phase='Completed' WHERE id=?",[$r['id']]);
  q("UPDATE acars_flight_details SET ended_at=UTC_TIMESTAMP(),result='completed',report_id=? WHERE session_id=?",[$report,$r['id']]);
  $result=['state'=>'closed','result'=>'completed','reportId'=>$report,'score'=>$score/200];
 });fdr_reply(200,$result);
}

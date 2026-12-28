using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
class RoutingTests {
 static readonly BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Static;
 static object Call(string name,params object[] args){
 return typeof(JenJen).GetMethod(name,Flags).Invoke(null,args);
 }
 static void Assert(bool ok,string label){
 if(!ok)throw new Exception(label);
 Console.WriteLine("OK "+label);
 }
 static object Grade(params long[] values){return Call("Grade",values.ToList(),8);}
 static double Score(object result){return (double)result.GetType().GetField("score").GetValue(result);}
 static void Main(){
 Assert((int)Call("SavedMode",(object)new[]{"13"})==13,"Twitch mode persists");
 Assert((int)Call("VideoScore",15d,10d)>0,"accept sustained video");
 Assert((int)Call("VideoScore",14.9d,12d)==0,"reject low throughput");
 Assert((int)Call("VideoScore",50d,8d)==0,"reject video stalls");
 Assert((int)Call("VideoScore",30d,25d)>(int)Call("VideoScore",35d,15d),"prefer steady route");
 var relay=new Relay{provider="VPNBook",host="de20.vpnbook.com",port=25000,udpIp="8.8.8.8",tcpPort=443,profile="proto udp4\nremote 8.8.8.8 25000\nremote 8.8.8.8 53\nremote-cert-tls server\n"};
 var fallback=relay.TcpCopy();
 Assert(fallback.profile=="proto tcp4-client\nremote 8.8.8.8 443\nremote-cert-tls server\n"&&relay.profile.Contains("udp4")&&fallback.Addr!=relay.Addr,"TCP copy preserves TLS and separates history");
 var up=new List<Relay>{relay,new Relay{host="next"}};
 var down=new List<Relay>{fallback};
 var order=(List<Relay>)Call("Alternate",up,down,new List<string>());
 Assert(order[0]==relay&&order[1]==fallback&&order.Count==3,"UDP then TCP");
 var hot=(List<Relay>)Call("Alternate",up,down,new List<string>{"expired",fallback.Addr});
 Assert(hot[0]==fallback&&hot[1]==relay&&hot.Count==3,"only current successful TCP profile preferred");
 Assert((bool)Call("Matches",new Relay{host=relay.host,port=25000},relay.Addr),"prioritize UDP before profile downloads");
 Assert((bool)Call("Matches",relay,fallback.Addr)&&!(bool)Call("Matches",relay,"tcp/unknown"),"only listed endpoint eligible");
 var reserve=(List<Relay>)Call("Reserve",relay,order);
 Assert(reserve.Count==2&&reserve.First()==fallback&&!reserve.Contains(relay),"early UDP has unique TCP backup");
 var independent=new Relay{host="other",provider="RiseupVPN",tcp=true};
 Assert(((List<Relay>)Call("Reserve",relay,new List<Relay>{relay,fallback,independent})).First()==independent,"prefer independent backup when same host failed");
 Assert(((List<Relay>)Call("Reserve",fallback,hot)).SequenceEqual(up.AsEnumerable().Reverse()),"early TCP has UDP backup");
 var only=(List<Relay>)Call("Alternate",up,new List<Relay>(),new List<string>{"expired"});
 Assert(only.SequenceEqual(up),"stale history ignored with no TCP");

 Assert((int)Call("SavedMode",(object)new string[0])==12,"new setup defaults to VPN");
 Assert((int)Call("SavedMode",(object)new[]{"12"})==12,"mandatory VPN persists");
 Assert((int)Call("SavedMode",(object)new[]{"0"})==0,"ordinary VPN retained");
 Assert((int)Call("SavedMode",(object)new[]{"11"})==11,"previous split preference retained");
 Assert((int)Call("SavedMode",(object)new[]{"2"})==12,"invalid profile uses VPN");

 Assert((double)Call("ProbeDelay",new double[]{23.0},0)==23&&(double)Call("ProbeDelay",new double[]{23.0},-1)==155,"use live delay and keep unmeasured candidates");
 var sample=@"{""locations"":{""Paris"":{""country_code"":""FR""}},""gateways"":[{""location"":""Paris"",""ip_address"":""8.8.8.8"",""host"":""vpn02-par.riseup.net"",""capabilities"":{""transport"":[{""type"":""openvpn"",""ports"":[""53"",""80"",""1194""],""protocols"":[""udp""]}]}}]}";
 Assert(JenJen.RiseEntries(sample).Single().cc=="FR","LEAP UDP profiles");
 Assert(JenJen.RiseEntries(sample.Replace("riseup.net","example.net")).Count==0,"reject unrelated host");
 Assert(JenJen.RiseEntries(sample.Replace("8.8.8.8","192.168.0.1")).Count==0,"reject private IP");
 Assert(JenJen.RiseEntries(sample.Replace("udp","tcp")).Count==0,"require UDP");
 Assert(JenJen.RiseEntries(sample.Replace("1194","992")).Count==0,"only published ports");
 Assert(JenJen.RiseEntries("{}").Count==0,"missing catalog");

 var mixed=new List<Relay>{new Relay(),new Relay(),new Relay{provider="Proton Free"},new Relay{provider="VPNBook"},new Relay{provider="RiseupVPN"}};
 var fair=(List<Relay>)Call("Fair",mixed);
 Assert(fair.Take(4).Select(r=>r.provider).Distinct().Count()==4&&fair[4]==mixed[1],"round robin with stable order");
 Assert(((List<Relay>)Call("Fair",mixed.Where(r=>r.provider!="Proton Free"))).Count==4,"no account needed");
 string example="{\"hostname\":\"de20.vpnbook.com\",\"ipAddress\":\"8.8.8.8\",\"countryCode\":\"DE\"}";
 Assert(UdpGate.BookEntries(example+example).Count==1,"unique book server");
 Assert(UdpGate.BookEntries(example.Replace("8.8.8.8","127.0.0.1")+example.Replace("vpnbook.com","test.example")).Count==0,"reject local and foreign servers");
 Assert(UdpGate.BookPassword("Username: vpnbook. Password: fake. Username: vpnbook. Password: other.")=="","reject conflicting login hints");
 bool rejected=false;
 try{UdpGate.Proton("proto udp\nremote 8.8.8.8 443\nup script","nl-free.ovpn","test","test");}catch(FormatException){rejected=true;}
 Assert(rejected,"require trusted proton profile");
 var direct50=Call("Grade",Enumerable.Repeat(62L,50).ToList(),50);
 Assert((bool)Call("GoodDirect",direct50),"50 clean responses qualify");
 Assert(!(bool)Call("GoodDirect",Call("Grade",Enumerable.Repeat(62L,49).ToList(),50)),"even one missed reply fails");
 Assert(!(bool)Call("GoodDirect",Call("Grade",Enumerable.Repeat(91L,50).ToList(),50)),"slow direct route");
 Assert(!(bool)Call("GoodDirect",Call("Grade",Enumerable.Repeat(62L,49).Concat(new long[]{90}).ToList(),50)),"unstable direct route");
 Assert(!(bool)Call("Improves",Grade(65,65,65,65,65,65,65,65),direct50),"avoid slower VPN");
 Assert((bool)Call("Improves",Grade(54,54,54,54,54,54,54,54),direct50),"faster VPN");
 Assert(!(bool)Call("PreferGameVpn",Grade(60,60,60,60,60,60,60,60),direct50),"split prefers direct for tiny improvements");
 Assert((bool)Call("PreferGameVpn",Grade(40,40,40,40,40,40,40,40),direct50),"split allows faster healthy VPN");
 Assert(!(bool)Call("PreferGameVpn",Grade(35,35,35,35,35,35,35),direct50),"split rejects VPN loss");
 Assert(!(bool)Call("PreferGameVpn",null,direct50),"missing VPN measurement keeps game direct");
 var missed=Call("Grade",Enumerable.Repeat(60L,49).ToList(),50);
 Assert((bool)Call("PreferGameVpn",Grade(75,75,75,75,75,75,75,75),missed),"allow modest latency cost for clean route");
 Assert(!(bool)Call("PreferGameVpn",Grade(90,90,90,90,90,90,90,90),missed),"reject large penalty");
 Assert(!(bool)Call("Playable",missed,direct50),"reject 49 of 50 in final VPN check");
 var stable=Grade(48,49,48,47,48,49,48,48);
 var jitter=Grade(34,35,34,36,34,35,123,35);
 var loss=Grade(26,25,23,26,24,27,25);
 Assert(Score(stable)<Score(jitter)&&Score(stable)<Score(loss),"penalty for jitter and packet loss");
 Assert(Grade(5,5,5,5)==null,"no false low ping from missing replies");
 Assert(Call("Advice",stable,loss).ToString().Contains("Напрямую"),"warn about slower tunnel");
 Assert(Call("Advice",stable,null).ToString().Contains("Нет"),"do not claim unreachable site is reachable");
 Assert((bool)Call("ValidHost","ping-gb.ds.on.epicgames.com"),"public target");
 foreach(string h in new[]{"127.0.0.1","10.2.0.1","::1","http://example.com","a.b:80"})
 Assert(!(bool)Call("ValidHost",h),"refuse "+h);
 var plain=Grade(61,61,61,61,61,61,61,61);
 Assert(!(bool)Call("Playable",Grade(290,290,290,290,290,290),plain),"reject 290 ms with 25% loss");
 Assert(!(bool)Call("Playable",Grade(290,290,290,290,290,290,290,290),null),"reject excessive ping without baseline");
 Assert(!(bool)Call("Playable",null,plain),"reject no response");
 Assert(!(bool)Call("Playable",loss,plain)&&!(bool)Call("Playable",jitter,plain),"reject loss and high jitter");
 Assert((bool)Call("Playable",stable,plain),"accept healthy result");
 Assert(!(bool)Call("Playable",Grade(102,102,102,102,102,102,102,102),plain),"reject excessive penalty over direct");
 var far=Grade(158,158,158,158,158,158,158,158);
 Assert((bool)Call("Playable",far,far),"allow stable distant region");
 var data=File.ReadAllText("regions.txt");
 Assert(Call("ParseRegions",data)!=null,"bundled region data");
 Assert(Call("ParseRegions",data.Replace("de","example.com"))==null,"reject foreign domains");
 Assert(Call("ParseRegions",data.Replace("gb","gb\nx"))==null,"reject extra lines");
 Assert(IdleGuard.ProtectedApp("FortniteClient-Win64-Shipping"),"game recognized");
 Assert(!IdleGuard.Quiet(1,120000,true)&&!IdleGuard.Quiet(-1,0,true)&&!IdleGuard.Quiet(100,101,false)&&IdleGuard.Quiet(10,2000,true),"traffic guard");
 Assert(!IdleGuard.Better(50,40)&&IdleGuard.Better(180,95),"avoid a marginal handover");
 var guard=new Stability();
 Assert(!guard.Failed(false)&&!guard.Failed(false)&&!guard.Failed(true)&&!guard.Failed(false)&&!guard.Failed(false)&&guard.Failed(false),"three failures in sequence");
 Assert(UdpGate.Parse("invalid\nx,y,z\n").Count==0,"reject malformed records");
 }
}

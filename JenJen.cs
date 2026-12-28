using System.Security.Cryptography;
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Net.NetworkInformation;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Globalization;

[assembly: System.Reflection.AssemblyTitle("Jen Jen Link")]
[assembly: System.Reflection.AssemblyProduct("Jen Jen Link")]
[assembly: System.Reflection.AssemblyVersion("0.13.0.0")]
class Quality {
 public int good,bad,seconds,ms,prior;public long when;
 public double Adjust(double raw){
 double weight=Math.Exp(-Math.Max(0,(DateTime.UtcNow.Ticks-when)/(double)TimeSpan.TicksPerDay)/3);
 double delta=(bad*48.0-good*5)/(good+bad+2)+Math.Min(ms,10000)/1000.0-Math.Min(7,seconds/900.0);
 return raw+weight*Math.Max(-Math.Min(12,raw*.18),Math.Min(36,delta));
 }
 public void SaveResult(bool ok,int duration,int latency){
 if(good+bad>=24){good/=2;bad/=2;seconds/=2;}
 if(ok){good++;ms=ms==0?latency:(ms*2+latency)/3;}else bad++;
 seconds+=Math.Min(7200,duration);when=DateTime.UtcNow.Ticks;
 }
}
class LocalBook {
 string dir;
 public Dictionary<string,Quality> stats=new Dictionary<string,Quality>();
 public LocalBook(string d){
 dir=d;
 try{foreach(var row in File.ReadLines(Path.Combine(dir,"quality.txt")).Take(2000)){
 var a=row.Split('|');if(a.Length!=6&&a.Length!=7)continue;
 var q=new Quality{good=int.Parse(a[1]),bad=int.Parse(a[2]),seconds=int.Parse(a[3]),ms=int.Parse(a[4]),when=long.Parse(a[5])};
 if(a.Length==7)int.TryParse(a[6],out q.prior);
 if(q.when>DateTime.UtcNow.AddDays(-14).Ticks&&q.good>=0&&q.bad>=0&&q.good+q.bad<=30)stats[a[0]]=q;
 }}catch{}
 }
 public double Rate(Relay r){Quality q;return stats.TryGetValue(r.Addr,out q)?q.Adjust(r.rank):r.rank;}
 public void Note(Relay r,bool ok,int seconds,int ms){
 Quality q;if(!stats.TryGetValue(r.Addr,out q))stats[r.Addr]=q=new Quality();
 if(ok&&r.rank>0&&r.rank<20000)q.prior=(int)Math.Round(r.rank);
 q.SaveResult(ok,seconds,ms);Write();
 }
 public void Write(){
 try{Directory.CreateDirectory(dir);File.WriteAllLines(Path.Combine(dir,"quality.txt"),stats.OrderByDescending(k=>k.Value.when).Take(2000).Select(k=>string.Join("|",k.Key,k.Value.good,k.Value.bad,k.Value.seconds,k.Value.ms,k.Value.when,k.Value.prior)));}catch{}
 }
 public List<Relay> Merge(List<Relay> fresh,bool current,string html){
 var map=new Dictionary<string,string>();
 var time=DateTime.UtcNow;
 var denied=new HashSet<string>();
 foreach(var row in Regex.Split(html,@"(?i)<tr\b[^>]*>"))
 if(Regex.IsMatch(row,"academic use|research only|academic only",RegexOptions.IgnoreCase))
 foreach(Match m in Regex.Matches(row,@"(?i)[a-z0-9-]+\.opengw\.net"))denied.Add(m.Value.ToLowerInvariant());
 foreach(var r in fresh)map[r.host]=string.Join("|",r.host,r.port,r.cc,current?time.Ticks:0);
 try{
 string f=Path.Combine(dir,"catalog.txt");
 if(File.Exists(f))foreach(var row in File.ReadLines(f).Take(500)){
 var a=row.Split('|');int port;long ticks;
 if(a.Length!=4||!Regex.IsMatch(a[0],@"\A[a-z0-9-]{1,63}\.opengw\.net\z")||!Regex.IsMatch(a[2],"^[A-Z]{2}$")||!int.TryParse(a[1],out port)||port<1||port>65535||!long.TryParse(a[3],out ticks)||ticks<time.AddHours(-24).Ticks||ticks>time.Ticks||denied.Contains(a[0])||map.ContainsKey(a[0]))continue;
 if(fresh.Count>=500)break;
 fresh.Add(new Relay{host=a[0],port=port,cc=a[2],old=true,speed=10});map[a[0]]=row;
 }
 if(current){Directory.CreateDirectory(dir);File.WriteAllLines(f,map.Values);}
 }catch{}
 return fresh;
 }
}

class Relay {
 public bool tcp,fastDial;
 public int tcpPort;
 public Relay TcpCopy(){
 if((provider!="VPNBook"||tcpPort!=443)&&(provider!="RiseupVPN"||tcpPort!=80))throw new InvalidOperationException();
 if(tcp||!profile.Contains("proto udp4\n"))throw new InvalidOperationException();
 var x=(Relay)MemberwiseClone();
 x.port=tcpPort;x.tcp=true;
 string body=Regex.Replace(profile,@"(?m)^remote [^\n]+\n","");
 x.profile=body.Replace("proto udp4\n","proto tcp4-client\nremote "+udpIp+" "+tcpPort+"\n");
 return x;
 }
 public string provider="VPN Gate";public string udpIp,profile; public bool extra; public bool old,validated,quickStart;
 public string host,cc; public int port,load; public double speed,ms,jitter,rank;
 public string Addr {get{return (tcp?"tcp/":profile!=null?"udp/":"")+host+(port==443?"":":"+port);}}
 public string Country {get{try{return new RegionInfo(cc).DisplayName;}catch{return cc;}}}
 public static string Find(string s,string pat){return Regex.Match(s,pat,RegexOptions.IgnoreCase).Groups[1].Value;}
 public static List<Relay> Parse(string html){
 var all=new List<Relay>();
 foreach(string row in Regex.Split(html,@"(?i)<tr\b[^>]*>")){
 if(row.IndexOf("SSTP Hostname",StringComparison.OrdinalIgnoreCase)<0||Regex.IsMatch(row,"academic use|research only|academic only",RegexOptions.IgnoreCase))continue;
 var m=Regex.Match(row,@"SSTP Hostname\s*:(?:\s|<[^>]*>)*(?<h>[a-zA-Z0-9-]{1,63}\.opengw\.net)(?::(?<p>\d{1,5}))?<",RegexOptions.IgnoreCase);
 if(!m.Success)continue;
 var r=new Relay{host=m.Groups["h"].Value.ToLowerInvariant(),port=m.Groups["p"].Success?int.Parse(m.Groups["p"].Value):443,cc=Find(row,@"flags/([a-z]{2})\.png").ToUpperInvariant()};
 if(r.port<1||r.port>65535||r.cc.Length!=2||all.Any(x=>x.host==r.host))continue;
 int.TryParse(Find(row,@"(\d+) sessions"),out r.load);
 double.TryParse(Find(row,@"([\d.]+) Mbps"),NumberStyles.Float,CultureInfo.InvariantCulture,out r.speed);
 all.Add(r);if(all.Count>=500)break;
 }return all;
 }
 public static void RefreshCsv(List<Relay> list,string csv){
 foreach(string line in csv.Split('\n')){
 var f=line.Split(new[]{','},14);if(f.Length<13)continue;
 var r=list.FirstOrDefault(x=>x.host==f[0]+".opengw.net");if(r==null)continue;
 if(f[12].ToLowerInvariant().Contains("academic use")){list.Remove(r);continue;}
 long bits;int load;
 if(long.TryParse(f[4],out bits)&&bits>0)r.speed=bits/1000000.0;
 if(int.TryParse(f[7],out load)&&load>=0)r.load=load;
 }}
 public static bool Public(IPAddress a){
 if(a.AddressFamily!=AddressFamily.InterNetwork)return false;
 var b=a.GetAddressBytes();int x=b[0],y=b[1];
 return x>0&&x<224&&x!=10&&x!=127&&!(x==169&&y==254)&&!(x==192&&y==168)&&!(x==172&&y>=16&&y<=31)&&!(x==100&&y>=64&&y<=127)&&!(x==198&&(y==18||y==19));
 }
 public void Score(List<double> samples){
 samples.Sort();ms=samples[samples.Count/2];jitter=samples.Last()-samples.First();
 rank=ms+jitter*1.4+Math.Min(22,load*0.25)+60/Math.Sqrt(Math.Max(1,speed))+(3-samples.Count)*200;
 }
  // Verify that the published endpoint actually accepts a trusted TLS handshake.
 public async Task<bool> CheckTls(CancellationToken ct){
 try{
 using(var c=new TcpClient()){
 var connect=c.ConnectAsync(host,port);
 if(await Task.WhenAny(connect,Task.Delay(1800,ct))!=connect)return false;
 await connect;
 using(var tls=new System.Net.Security.SslStream(c.GetStream(),false)){
 var timer=Stopwatch.StartNew();
 var handshake=tls.AuthenticateAsClientAsync(host,null,System.Security.Authentication.SslProtocols.Tls12,false);
 if(await Task.WhenAny(handshake,Task.Delay(2700,ct))!=handshake)return false;
 await handshake;
 rank+=timer.Elapsed.TotalMilliseconds*0.35;
 validated=tls.IsAuthenticated;return validated;
 }}}
 catch{return false;}
 }
 public async Task<bool> Probe(CancellationToken ct,bool quick=false){
 try{
 var dns=Dns.GetHostAddressesAsync(host);
 if(await Task.WhenAny(dns,Task.Delay(3000,ct))!=dns)return false;
 var ips=await dns;if(ips.Any(a=>a.AddressFamily==AddressFamily.InterNetwork&&!Public(a)))return false;
 var ip=ips.FirstOrDefault(Public);if(ip==null)return false;
 var times=new List<double>();
 for(int n=0;n<3;n++){
 ct.ThrowIfCancellationRequested();
 using(var c=new TcpClient()){
 var sw=Stopwatch.StartNew();var connect=c.ConnectAsync(ip,port);
 try{if(await Task.WhenAny(connect,Task.Delay(1700,ct))==connect){await connect;times.Add(sw.Elapsed.TotalMilliseconds);}}catch(SocketException){}
 }
 if(n==0&&times.Count==0)return false;
 if(quick){ms=times[0];rank=ms+Math.Min(22,load*0.25)+60/Math.Sqrt(Math.Max(1,speed));return true;}
 await Task.Delay(90,ct);
 }
 if(times.Count<2)return false;Score(times);return true;
 }catch(OperationCanceledException){throw;}catch{return false;}
 }
}
class Link {
  static readonly string session=Guid.NewGuid().ToString("N").Substring(0,8);
 static int sequence;static HashSet<string> profiles=new HashSet<string>();static string standby;
 public static readonly string Primary="JenJen-Auto-"+session;
 public static string Name=Primary;
 static string prepared;
 static Task<int> staging;
 public static bool AnyUp(){if(UdpGate.Active)return true;try{return NetworkInterface.GetAllNetworkInterfaces().Any(n=>profiles.Contains(n.Name)&&n.OperationalStatus==OperationalStatus.Up);}catch(NetworkInformationException){return true;}}
 static readonly string sys=Environment.SystemDirectory;
 static string ps=Path.Combine(sys,@"WindowsPowerShell\v1.0\powershell.exe");
 static string ras=Path.Combine(sys,"rasdial.exe");
  public static bool Up(){if(UdpGate.Active)return UdpGate.Up();
 try{return NetworkInterface.GetAllNetworkInterfaces().Any(n=>n.Name==Name&&n.NetworkInterfaceType==NetworkInterfaceType.Ppp&&n.OperationalStatus==OperationalStatus.Up);}
 catch(NetworkInformationException){return false;}
 }
 static Task<int> Run(string exe,string args,int timeout,CancellationToken ct){
 return Task.Run(()=>{
 ct.ThrowIfCancellationRequested();
 using(var p=new Process{StartInfo=new ProcessStartInfo(exe,args){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=sys}}){
 p.Start();
 var sw=Stopwatch.StartNew();
 bool cancelling=false;
 while(!p.WaitForExit(150)){
 if(!cancelling&&!ct.IsCancellationRequested&&sw.ElapsedMilliseconds<timeout)continue;
 if(exe==ras&&timeout>9000&&!cancelling){
 cancelling=true;sw.Restart();timeout=8000;
 Run(ras,Name+" /disconnect",5000,CancellationToken.None).Wait(5500);
 continue;
 }
 if(cancelling&&sw.ElapsedMilliseconds<timeout)continue;
 try{p.Kill();p.WaitForExit(1500);}catch{}
 ct.ThrowIfCancellationRequested();return -1;
 }
 return p.ExitCode;
 }});
 }
 static Task<int> PS(string cmd,CancellationToken ct){
 return Run(ps,"-NoLogo -NoProfile -NonInteractive -Command \"$ErrorActionPreference='Stop'; Import-Module ($PSHOME+'\\Modules\\VpnClient\\VpnClient.psd1'); "+cmd+"\"",18000,ct);
 }
 static async Task<int> Configure(string Name,Relay r,CancellationToken ct){
 if(!Regex.IsMatch(r.host,@"\A[a-z0-9-]{1,63}\.opengw\.net\z")||r.port<1||r.port>65535)throw new Exception("Адрес отклонён");
 profiles.Add(Name);
 string args=" -Name '"+Name+"' -ServerAddress '"+r.Addr+"' -TunnelType Sstp -AuthenticationMethod MSChapv2 -EncryptionLevel Required -SplitTunneling:$false -Force";
 int code=await PS("if(Get-VpnConnection -Name '"+Name+"' -ErrorAction SilentlyContinue){Set-VpnConnection"+args+"}else{Add-VpnConnection"+args+"}",ct);
  return code;
 }
 public static void Prepare(Relay next,CancellationToken ct){if(next!=null&&next.profile!=null)return;
 prepared=next==null?null:next.Addr;
 standby="JenJen-Reserve-"+session+"-"+(++sequence);
 staging=next==null?null:Configure(standby,next,ct);
 }
 public static async Task<int> Dial(Relay r,CancellationToken ct){
 if(r.profile!=null)return await UdpGate.Dial(r,ct);
 bool staged=staging!=null && await staging==0 && prepared==r.Addr;
 staging=null;prepared=null;
 if(staged)Name=standby;
 else if(await Configure(Name,r,ct)!=0)return -2;
 ct.ThrowIfCancellationRequested();
 int code=await Run(ras,Name+" vpn vpn",45000,ct);
 if(code==633||code==756)throw new Exception("Windows "+code+" · Порт занят. Выберите UDP или перезапустите Windows.");
 return code;
 }
 // Require Windows to release the specific profile before another dial.
 static async Task<bool> Release(string profile){
 if(!profiles.Contains(profile))return true;
 string cmd="$n='"+profile+"';for($i=0;$i -lt 24;$i++){"+
 "$v=Get-VpnConnection -Name $n -ErrorAction SilentlyContinue;"+
 "if(!$v){exit 0};if($v.ConnectionStatus -eq 'Disconnected'){try{"+
 "Remove-VpnConnection -Name $n -Force -ErrorAction Stop;"+
 "if(!(Get-VpnConnection -Name $n -ErrorAction SilentlyContinue)){exit 0}"+
 "}catch{}};Start-Sleep -Milliseconds 400};exit 1";
 if(await PS(cmd,CancellationToken.None)!=0)return false;
 profiles.Remove(profile);return true;
 }
 public static async Task<int> Stop(){
 if(UdpGate.Active)return await UdpGate.Stop();
 var profile=Name;
 if(!profiles.Contains(profile))return 0;
 await Run(ras,profile+" /disconnect",9000,CancellationToken.None);
 if(!await Release(profile)||AnyUp())throw new Exception("Windows не освободила VPN. Подбор остановлен.");
 return 0;
 }
 public static async Task Cleanup(){
 if(UdpGate.Active)await UdpGate.Stop();
 if(staging!=null)try{await staging;}catch{}
 staging=null;prepared=null;
 try{await Stop();}catch{}
 foreach(string n in profiles.ToArray())if(n!=Name)await Release(n);
 if(profiles.Count>0)throw new Exception("Проверьте оставшиеся профили Windows");
 }

}
static class IdleGuard {
 [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
 struct Input {public uint size,tick;}
 [System.Runtime.InteropServices.DllImport("user32.dll")]
 static extern bool GetLastInputInfo(ref Input info);
 [System.Runtime.InteropServices.DllImport("shell32.dll")]
 static extern int SHQueryUserNotificationState(out int state);
 public static bool ProtectedApp(string name){
 return Regex.IsMatch(name,@"^(Fortnite|EasyAntiCheat|BEService|VALORANT|RiotClientUxRender|cs2$|dota2$|r5apex|Overwatch|GTA5|RocketLeague|Minecraft|RobloxPlayer|League of Legends|TslGame|Discord|Zoom$|Teams$|ms-teams|Skype|obs64|GameBarFT)",RegexOptions.IgnoreCase);
 }
 public static bool Safe(){
 try{
 var info=new Input{size=8};int state;
 if(!GetLastInputInfo(ref info)||unchecked((uint)Environment.TickCount-info.tick)<300000u)return false;
 if(SHQueryUserNotificationState(out state)!=0||state!=5)return false;
 bool busy=false;
 foreach(var proc in Process.GetProcesses()){
 using(proc){if(!busy&&ProtectedApp(proc.ProcessName))busy=true;}
 }
 return !busy;
 }catch{return false;}
 }
 public static long Bytes(){
 try{
 var nic=NetworkInterface.GetAllNetworkInterfaces().First(n=>n.Name==Link.Name&&n.OperationalStatus==OperationalStatus.Up);
 var stats=nic.GetIPv4Statistics();return stats.BytesReceived+stats.BytesSent;
 }catch{return -1;}
 }
 public static bool Better(double current,double other){
 return other+25<current && other<current*.7;
 }
 public static bool Quiet(long before,long after,bool safe){
 return safe&&before>=0&&after>=before&&after-before<24576;
 }
}

class Stability {
 int fails;
 public bool Failed(bool healthy){if(healthy)fails=0;else fails++;return fails>=3;}
}
class JenJen:Form {
 static readonly Color pink=Color.FromArgb(255,170,204), muted=Color.FromArgb(193,183,208), mint=Color.FromArgb(119,229,202);
 string title="Готово к подключению",detail="Выберем сервер с учётом скорости и стабильности",pool="Загрузится при подключении";
 string location="Автовыбор",lag="—",spread="—";
 int swaps;bool live,closing,cleaning,attempted;
 CancellationTokenSource run;
 List<Relay> relays=new List<Relay>();
 Dictionary<string,DateTime> cooldown=new Dictionary<string,DateTime>();
 string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SakuraLink");
 DateTime next=DateTime.MinValue;
 Rectangle action=new Rectangle(92,297,336,56),mini=new Rectangle(424,8,40,36),exit=new Rectangle(468,8,40,36);
 Point drag;bool moving;int hover;
 protected override void OnHandleCreated(EventArgs e){
 base.OnHandleCreated(e);
 using(var path=new GraphicsPath()){
 path.AddArc(0,0,36,36,180,90);path.AddArc(484,0,36,36,270,90);path.AddArc(484,654,36,36,0,90);path.AddArc(0,654,36,36,90,90);path.CloseFigure();
 Region=new Region(path);
 }}
 NotifyIcon tray=new NotifyIcon();
 LocalBook book;int answered;bool manual;Rectangle swap=new Rectangle(285,309,202,54);
 public JenJen(){book=new LocalBook(dir);
 try{var saved=File.ReadAllLines(Path.Combine(dir,"mode.txt"));mode=SavedMode(saved);if(mode==2)custom=saved[1];}catch{mode=Full;}
 if(mode==Twitch)detail=TwitchHint;else if(RoutedMode)detail=FullHint;else if(mode==Split)detail=SplitHint;else if(mode==Smart)detail="Проверим регионы. Если нужно, подключим VPN.";else if(Gaming)detail="IP будет меняться. Дождитесь окончания подбора.";
 Text="Jen Jen Link";ClientSize=new Size(520,690);FormBorderStyle=FormBorderStyle.None;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;
 BackColor=Color.FromArgb(23,19,36);DoubleBuffered=true;
  using(var data=typeof(JenJen).Assembly.GetManifestResourceStream("JenJen.ico"))
 using(var artwork=new Icon(data,32,32)){Icon=(Icon)artwork.Clone();}
 tray.Icon=Icon;tray.Text=Text;
 tray.Click+=delegate{Show();WindowState=FormWindowState.Normal;Activate();tray.Visible=false;};
 Resize+=delegate{if(WindowState==FormWindowState.Minimized){tray.Visible=true;Hide();}};
 FormClosed+=delegate{if(scene!=null)scene.Dispose();tray.Dispose();};
 FormClosing+=delegate(object sender,FormClosingEventArgs e){if(run!=null){closing=true;e.Cancel=true;run.Cancel();}};
  MouseDown+=delegate(object sender,MouseEventArgs e){
 if(e.Button==MouseButtons.Left&&e.Y<180&&!sources.Contains(e.Location)&&!exit.Contains(e.Location)&&!mini.Contains(e.Location)){moving=true;drag=e.Location;Capture=true;}
 };
 MouseUp+=delegate{moving=false;Capture=false;};
 MouseCaptureChanged+=delegate{if(!Capture)moving=false;};
 MouseLeave+=delegate{hover=0;Invalidate();};
 MouseMove+=delegate(object sender,MouseEventArgs e){
 if(moving){Left+=e.X-drag.X;Top+=e.Y-drag.Y;return;}
 int h=run==null&&sources.Contains(e.Location)?7:run==null&&protocol.Contains(e.Location)?6:run==null&&modeButton.Contains(e.Location)?5:live&&!Gaming&&!autoPinned&&swap.Contains(e.Location)?4:action.Contains(e.Location)?1:mini.Contains(e.Location)?2:exit.Contains(e.Location)?3:0;
 if(h!=hover){hover=h;Invalidate();}
 Cursor=h>0?Cursors.Hand:Cursors.Default;
 };
 MouseClick+=delegate(object sender,MouseEventArgs e){
 if(e.Button!=MouseButtons.Left)return;
 if(run==null&&sources.Contains(e.Location)){Sources();return;}
 if(run==null&&protocol.Contains(e.Location)){
 if(mode==Split&&udp){MessageBox.Show(this,"Для режима «Игра + VPN» нужен OpenVPN / UDP.");return;}
 if(!udp&&!File.Exists(UdpGate.Engine)){OfferUdp();return;}
 udp=!udp;Invalidate();return;
 }
 if(run==null&&!installing&&modeButton.Contains(e.Location)){PickMode();return;}
 if(live&&!Gaming&&!autoPinned&&swap.Contains(e.Location)&&!cleaning){if(MessageBox.Show(this,"Сменится внешний IP. Звонок или игра могут прерваться. Продолжить?","Сменить сервер",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes||!live)return;manual=true;ShowState("Меняем сервер","Текущее соединение будет прервано");return;}if(exit.Contains(e.Location))Close();
 else if(mini.Contains(e.Location))WindowState=FormWindowState.Minimized;
 };
 MouseClick+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left&&action.Contains(e.Location))Toggle();};
 KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Enter||e.KeyCode==Keys.Space){e.SuppressKeyPress=true;Toggle();}};
 }
 void Txt(Graphics g,string t,float size,Color c,int x,int y,int w,bool bold=false,bool center=false){
 using(var f=new Font(bold?"Segoe UI Semibold":"Segoe UI",size,FontStyle.Regular,GraphicsUnit.Pixel))
 using(var b=new SolidBrush(c))using(var fmt=new StringFormat{Alignment=center?StringAlignment.Center:StringAlignment.Near,FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter})
 g.DrawString(t,f,b,new RectangleF(x,y,w,size*1.8f),fmt);
 }
 void Box(Graphics g,int x,int y,int w,int h,int r,Color c){
 using(var p=new GraphicsPath())using(var b=new SolidBrush(c)){
 p.AddArc(x,y,r,r,180,90);p.AddArc(x+w-r,y,r,r,270,90);p.AddArc(x+w-r,y+h-r,r,r,0,90);p.AddArc(x,y+h-r,r,r,90,90);p.CloseFigure();g.FillPath(b,p);}
 }
 static void Flower(Graphics g,float x,float y,float s,Color col){
 var saved=g.Save();g.TranslateTransform(x,y);g.ScaleTransform(s,s);
 using(var b=new SolidBrush(col)){for(int i=0;i<5;i++){g.RotateTransform(72);g.FillEllipse(b,-4,-11,8,12);}}
 g.FillEllipse(Brushes.LemonChiffon,-2,-2,4,4);g.Restore(saved);
 }
 static Color Hex(string code){return ColorTranslator.FromHtml("#"+code);}
 static void Landscape(Graphics g){
 var saved=g.Save();
 var rand=new Random(653);
 using(var sky=new LinearGradientBrush(new Point(0,0),new Point(0,210),Hex("221933"),Hex("FFB493"))){
 sky.InterpolationColors=new ColorBlend{Colors=new[]{Hex("201832"),Hex("493462"),Hex("98597E"),Hex("FFB0A2"),Hex("FFD2AC")},Positions=new[]{0f,.32f,.58f,.8f,1f}};
 g.FillRectangle(sky,0,0,520,210);}
 for(int i=0;i<80;i++){int x=rand.Next(520),y=rand.Next(4,132);float r=rand.Next(5,18)/10f;using(var b=new SolidBrush(Color.FromArgb(rand.Next(65,200),255,234,229)))g.FillEllipse(b,x,y,r,r);}
 for(int i=66;i>0;i--)using(var brush=new SolidBrush(Color.FromArgb(3,255,187,135)))g.FillEllipse(brush,220-i,58-i,80+2*i,80+2*i);
 using(var b=new LinearGradientBrush(new Point(0,59),new Point(0,146),Hex("FFF8DE"),Hex("FFBCAD")))g.FillEllipse(b,222,61,76,76);
 for(int k=0;k<3;k++){
 var points=new List<Point>{new Point(0,203)};
 double v=0;
 for(int x=0;x<=520;x+=2){
 v=v*.91+rand.NextDouble()*2-1;
 double y=144+k*16-0.17*Math.Abs(x-275)+Math.Sin(x*.032+2*k)*11+Math.Sin(x*.067+3*k)*3+v;
 points.Add(new Point(x,(int)y));}
 points.Add(new Point(520,203));
 using(var b=new LinearGradientBrush(new Point(0,80),new Point(0,192),Hex(new[]{"995D82","6C456A","382846"}[k]),Hex(new[]{"FFAE9E","CB8296","8C5377"}[k])))g.FillPolygon(b,points.ToArray());
 }
 using(var lake=new LinearGradientBrush(new Point(0,166),new Point(0,225),Hex("A96683"),Hex("171324")))g.FillRectangle(lake,0,166,520,60);
 for(int i=0;i<160;i++){int y=rand.Next(166,210);int d=(y-165)*2+7;using(var p=new Pen(Color.FromArgb(rand.Next(25,160),255,199,160),1))g.DrawLine(p,260+rand.Next(-d,d),y,260+rand.Next(-d,d),y);}
 using(var dark=new SolidBrush(Hex("171324"))){
 for(int j=0;j<2;j++){
 var t=g.Save();if(j==1){g.TranslateTransform(520,0);g.ScaleTransform(-1,1);}
 var coast=new GraphicsPath();coast.AddBezier(0,129+j*11,68,159,111,182,227,192+j*4);coast.AddLine(227,192+j*4,0,210);coast.CloseFigure();g.FillPath(dark,coast);
 for(int i=0;i<74;i++){int x=rand.Next(125);int y=139+(int)(x*.38)+j*8;int h=rand.Next(8,34)*(130-x)/116;
 g.FillPolygon(dark,new Point[]{new Point(x,y-h),new Point(x-h/4,y+3),new Point(x+h/4,y+3)});}
 g.Restore(t);}
 // Torii gate
 using(var p=new Pen(dark,4)){
 g.DrawLine(p,113,133,110,181);g.DrawLine(p,151,133,154,185);
 g.DrawLine(p,103,145,161,145);g.DrawLine(p,132,135,132,145);
 g.DrawBezier(p,95,128,115,134,149,134,169,128);p.Width=2;g.DrawLine(p,103,135,161,135);}
 }
 using(var p=new Pen(Hex("332135"),5)){
 g.DrawBezier(p,529,54,485,95,418,51,349,109);p.Width=1.8f;g.DrawBezier(p,468,75,441,70,433,38,390,46);
 g.DrawBezier(p,492,70,472,104,435,105,411,125);}
 for(int i=0;i<94;i++){
 int x=rand.Next(352,524);float y=75+(x-445)*(x-445)*.004f-(x-445)*.08f;
 if(i%3==0){x=rand.Next(393,449);y=45+(x-393)*.27f;}
 if(i%5==0){x=rand.Next(407,473);y=125-(x-407)*.55f;}
 Flower(g,x,y+rand.Next(-12,11),rand.Next(3,10)/12f,Hex(new[]{"FFB7C6","E780A0","FFE1D9","F796B3"}[rand.Next(4)]));}
 for(int i=0;i<13;i++){int x=rand.Next(289,503),y=rand.Next(100,195);var t=g.Save();g.TranslateTransform(x,y);g.RotateTransform(rand.Next(-70,45));using(var b=new SolidBrush(Color.FromArgb(175,255,174,196)))g.FillEllipse(b,0,0,rand.Next(3,8),2.6f);g.Restore(t);}
 g.Restore(saved);
 }
 Bitmap scene;
 protected override void OnPaint(PaintEventArgs e){
 var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
 if(scene==null){scene=new Bitmap(520,226);using(var canvas=Graphics.FromImage(scene)){canvas.Clear(BackColor);canvas.SmoothingMode=SmoothingMode.AntiAlias;Landscape(canvas);}}
 g.DrawImageUnscaled(scene,0,0);using(var fade=new LinearGradientBrush(new Point(0,181),new Point(0,214),Color.FromArgb(0,BackColor),BackColor))g.FillRectangle(fade,0,181,520,33);using(var dark=new SolidBrush(BackColor))g.FillRectangle(dark,0,214,520,12);
 g.DrawIcon(Icon,new Rectangle(23,16,30,30));Txt(g,"Jen Jen Link",20,Color.White,60,16,184,true);
 if(run==null){Box(g,282,11,131,31,15,Color.FromArgb(hover==7?205:160,49,29,60));Txt(g,"Источники",14,pink,282,17,131,true,true);}
 if(hover>=2&&hover<=3)Box(g,hover==2?424:468,8,40,36,18,Color.FromArgb(50,255,201,219));
 using(var pen=new Pen(Color.WhiteSmoke,1.6f)){g.DrawLine(pen,438,27,450,27);g.DrawLine(pen,483,21,493,31);g.DrawLine(pen,493,21,483,31);}
 var accent=live?mint:pink;
 string headline=cleaning?"Отключение…":live&&title=="Подключено"?location:title;
 Txt(g,headline,headline.Length>19?26:31,Color.White,20,207,480,true,true);
 Txt(g,cleaning?"Завершаем сеанс Windows":detail,15,muted,20,255,480,false,true);
 Box(g,110,279,300,26,20,hover==5?Hex("513751"):Hex("362940"));
 Txt(g,ModeName+(run==null?"   ▾":""),14,pink,115,280,290,true,true);
 action=new Rectangle(32,309,live?242:456,54);
 if(!live||Gaming||autoPinned)action=new Rectangle(60,309,400,54);
 Box(g,action.X,309,action.Width,54,32,hover==1?ControlPaint.Light(accent):accent);
 string button=cleaning?"Отключение…":directReady?"Готово":run==null?(mode==Smart?"Подобрать":"Подключиться"):live?"Отключиться":"Отменить";
 var cx=action.X+action.Width/2;
 if(run==null)using(var p=new Pen(BackColor,2.2f)){g.DrawArc(p,cx-88,328,17,17,-60,300);g.DrawLine(p,cx-79,325,cx-79,335);}
 Txt(g,button,18,BackColor,action.X+(run==null?13:0),323,action.Width,true,true);
 if(live&&!Gaming&&!autoPinned){Box(g,285,309,202,54,32,hover==4?Hex("513751"):Hex("362940"));Txt(g,"Сменить сервер",16,pink,285,325,202,true,true);}
 Box(g,26,390,468,153,36,Hex("272137"));
 using(var p=new Pen(Hex("41374E"))){g.DrawLine(p,46,444,474,444);g.DrawLine(p,182,464,182,523);g.DrawLine(p,339,464,339,523);}
 using(var b=new SolidBrush(live?mint:run==null?muted:pink))g.FillEllipse(b,48,413,9,9);
 Txt(g,cleaning?"Завершение":live?"VPN подключён":directReady?"VPN отключён":run==null?"VPN отключён":"Автоподбор",15,Color.White,66,406,212,true);
 Txt(g,(udp?(RoutedMode?(run==null?"UDP + TCP":usingTcp?"OpenVPN  /  TCP":"OpenVPN  /  UDP"):"OpenVPN  /  UDP"):"VPN Gate  /  SSTP")+(run==null?"   ⇄":""),14,run==null?pink:muted,291,407,188,true,true);
 string[] names={"Отклик","Разброс","Смены"},vals={lag,spread,swaps.ToString()};
 if(udp&&!Gaming)names=new[]{"HTTPS","Подключение","Смены"};
 if(mode==Twitch){names=new[]{"Мбит/с","Мин. Мбит/с","Смены"};vals=new[]{streamMean,streamLow,swaps.ToString()};}
 if(Gaming){names=new[]{"Пинг игры","Разброс","Потери"};vals=new[]{lag,spread,loss};}
 for(int i=0;i<3;i++){
 int x=26+i*156;Txt(g,vals[i],22,Color.White,x,459,156,true,true);Txt(g,names[i],14,muted,x,495,156,false,true);}
 if(directReady){Txt(g,"Прямой маршрут · "+Regions[chosen],16,mint,33,562,452,true);}else if(splitLive){Txt(g,"Замер перед игрой · "+splitBase.region,16,mint,33,562,420,true);}else if(Gaming&&live){
 DrawGraph(g);
 }else{
 Txt(g,relays.Count==0?"Каталог серверов":"В каталоге: "+relays.Count+"    ·    Ответили: "+answered,16,Color.White,33,562,323,true);
 Txt(g,Gaming?"Игра":scanning?"Проверка…":udp?"UDP":"↻  15 мин",14,pink,377,563,110,true,true);
 }
 Txt(g,pending.Length>0?pending:relays.Count==0?pool:"Стран: "+relays.Select(r=>r.cc).Distinct().Count()+"   ·   Европа: "+relays.Count(Europe)+"   ·   "+pool,14,muted,33,590,459);
 Txt(g,"Публичные серверы могут вести журналы. При обрыве",13,muted,33,631,460);
 Txt(g,"возможны прямой трафик и потеря игровой сессии.",13,muted,33,651,460);
 }

 static async Task<string> Fetch(string url,int seconds,CancellationToken ct){
 using(var h=new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false,AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate})
 using(var client=new HttpClient(h){Timeout=TimeSpan.FromSeconds(seconds),MaxResponseContentBufferSize=url.StartsWith("https://raw.githubusercontent.com/")?16000000:5000000}){
 client.DefaultRequestHeaders.UserAgent.ParseAdd("JenJenLink/0.13.0");
 using(var result=await client.GetAsync(url,ct)){result.EnsureSuccessStatusCode();return await result.Content.ReadAsStringAsync();}
 }}

 // Additional addresses must match two independently published lists.
 static bool Europe(Relay r){return (" GB FR DE NL PL FI SE ES IT CZ CH AT RO UA HR BE NO PT IE DK HU BG EE LV LT GR RS SK IS SI MD LU ").Contains(" "+r.cc+" ");}
 Task expansion=Task.FromResult(0);
 DateTime retryIndex;
 HashSet<string> excluded=new HashSet<string>();
 List<Relay> primary=new List<Relay>();
 string IndexPath {get{return Path.Combine(dir,"regional.txt");}}
 List<Relay> Combine(List<Relay> main,IEnumerable<Relay> more){
 return main.Concat(more.Where(x=>!excluded.Contains(x.host))).GroupBy(r=>r.host).Select(g=>g.First()).Take(500).ToList();
 }
 List<Relay> Regional(){
 var list=new List<Relay>();
 try{
 if(File.GetLastWriteTimeUtc(IndexPath)>DateTime.UtcNow.AddHours(-24))
 foreach(var line in File.ReadLines(IndexPath).Take(500)){
 var a=line.Split('|');int port;
 if(a.Length==3&&Regex.IsMatch(a[0],@"\Avpn[0-9]{1,12}\.opengw\.net\z")&&Regex.IsMatch(a[2],@"\A[A-Z]{2}\z")&&int.TryParse(a[1],out port)&&port>0&&port<=65535)
 list.Add(new Relay{host=a[0],port=port,cc=a[2],old=true,extra=true,speed=10});
 }
 }catch{}
 return list;
 }
 static HashSet<string> IndexKeys(string json){
 var keys=new HashSet<string>();
 var now=DateTime.UtcNow;
 foreach(string line in json.Split('\n')){
 if(line.Length>8192||line.Length<100||line.IndexOf("academic",StringComparison.OrdinalIgnoreCase)>=0)continue;
 string host=Relay.Find(line,"\"hostname\":\"(vpn[0-9]{1,12})\"");
 DateTime seen;
 if(host==""||!DateTime.TryParse(Relay.Find(line,"\"last_seen_at\":\"([^\"]+)\""),CultureInfo.InvariantCulture,DateTimeStyles.AdjustToUniversal,out seen)||seen<now.AddDays(-7)||seen>now.AddMinutes(10))continue;
 string cc=Relay.Find(line,"\"country_code\":\"([A-Z]{2})\"");
 foreach(Match port in Regex.Matches(Relay.Find(line,"\"probe_targets\":\\[([^\\]]*)\\]"),"\"port\":([0-9]{1,5})\\b"))
 keys.Add(host+".opengw.net|"+port.Groups[1].Value+"|"+cc);
 }
 return keys;
 }
 static void AddPage(string page,string cc,HashSet<string> keys,Dictionary<string,Relay> entries){
 foreach(string row in Regex.Split(page,@"(?i)<tr\b[^>]*>")){
 if(row.Length>32000||Regex.IsMatch(row,"academic|research only",RegexOptions.IgnoreCase))continue;
 var m=Regex.Match(row,@"data-protocol=""sstp""\s+data-supported=""1""\s+data-host=""(vpn[0-9]{1,12}\.opengw\.net)""\s+data-tcp=""([0-9]{1,5})""\s+data-username=""vpn""\s+data-password=""vpn""");
 if(!m.Success)continue;
 string h=m.Groups[1].Value;int port=int.Parse(m.Groups[2].Value);
 if(port>0&&port<=65535&&keys.Contains(h+"|"+port+"|"+cc))
 entries[h]=new Relay{host=h,port=port,cc=cc,old=true,extra=true,speed=10};
 }
 }
 async Task Expand(CancellationToken ct){
 try{
 if(DateTime.UtcNow<retryIndex||File.GetLastWriteTimeUtc(IndexPath)>DateTime.UtcNow.AddHours(-6))return;
 retryIndex=DateTime.UtcNow.AddMinutes(15);
 var json=await Fetch("https://raw.githubusercontent.com/GeorgeXie2333/vpngate-list-mirror/main/pool/servers.json",25,ct);
 var keys=await Task.Run(()=>IndexKeys(json),ct);json=null;
 if(keys.Count==0)return;
 var entries=new Dictionary<string,Relay>();var previous=Regional();int failures=0;
 var pages=new List<string>("gb fr nl de pl fi se ch it es cz at ro no ie be pt dk hr hu rs lt lv ee bg ua gr sk".Split(' '));
 foreach(string eur in new[]{"gb","fr","nl","de"})pages.Add(eur+"?page=2");
 for(int i=1;i<=19;i++)foreach(string region in new[]{"jp","kr"})pages.Add(region+"?page="+i);
 foreach(string item in pages){
 ct.ThrowIfCancellationRequested();
 var cc=item.Substring(0,2);
 try{
 string page=await Fetch("https://vpnhub.me/en/"+cc+"-sstp-vpn.html"+item.Substring(2),7,ct);
 ct.ThrowIfCancellationRequested();
 AddPage(page,cc.ToUpperInvariant(),keys,entries);failures=0;
 relays=Combine(primary,entries.Values.Concat(previous));Invalidate();
 if(Combine(primary,entries.Values).Count>=500)break;
 }catch(HttpRequestException){if(++failures>=5&&(cc=="jp"||cc=="kr"))break;}
 catch(TaskCanceledException){ct.ThrowIfCancellationRequested();if(++failures>=3)break;}
 await Task.Delay(950,ct);
 }
 ct.ThrowIfCancellationRequested();
 if(entries.Count>0 && entries.Count>=previous.Count/2 && failures<3){
 Directory.CreateDirectory(dir);
 File.WriteAllLines(IndexPath,entries.Values.Take(500).Select(r=>r.host+"|"+r.port+"|"+r.cc));
 relays=Combine(primary,entries.Values);Invalidate();
 }
 }catch(OperationCanceledException){retryIndex=DateTime.MinValue;}catch{}
 }
 async Task UpdateList(CancellationToken ct){
 if(DateTime.UtcNow<next&&relays.Count>0)return;
 string html="";string path=Path.Combine(dir,"pool.html");bool cached=false;
 List<Relay> fresh=new List<Relay>();
 try{
 html=await Fetch("https://www.vpngate.net/en/",12,ct);
 fresh=Relay.Parse(html);
 if(fresh.Count>0){try{Directory.CreateDirectory(dir);File.WriteAllText(path,html);}catch{}}
 }catch{}
 ct.ThrowIfCancellationRequested();
 if(fresh.Count==0){
 cached=true;
 try{if(File.Exists(path)&&File.GetLastWriteTimeUtc(path)>DateTime.UtcNow.AddHours(-24))fresh=Relay.Parse(File.ReadAllText(path));}catch{}
 }
 ct.ThrowIfCancellationRequested();fresh=book.Merge(fresh,!cached,html);
 if(fresh.Count>0){
 try{Relay.RefreshCsv(fresh,await Fetch("https://www.vpngate.net/api/iphone/",9,ct));}catch{}
 ct.ThrowIfCancellationRequested();
 }
 foreach(var row in Regex.Split(html,@"(?i)<tr\b[^>]*>"))
 if(Regex.IsMatch(row,"academic use|research only|academic only",RegexOptions.IgnoreCase))
 foreach(Match m in Regex.Matches(row,@"(?i)[a-z0-9-]+\.opengw\.net"))excluded.Add(m.Value.ToLowerInvariant());
 primary=fresh;relays=Combine(primary,Regional());
 next=DateTime.UtcNow.AddMinutes(cached?2:15);
 pool=relays.Count==0?"Каталог недоступен":(cached?"резервная копия":"Обновлено в "+DateTime.Now.ToString("HH:mm"));
 Invalidate();
 }
 void ShowState(string t,string d,bool connected=false){
 title=t;detail=d;live=connected;Invalidate();
 }
 static async Task<bool> Check(string url,string match,CancellationToken ct){
 try{var s=await Fetch(url,5,ct);return match.Length==0?s.Length==0:s.Contains(match);}catch{return false;}
 }
 static async Task<bool> Healthy(CancellationToken ct){
 if(!Link.Up())return false;
 using(var cancel=CancellationTokenSource.CreateLinkedTokenSource(ct)){
 var checks=new List<Task<bool>>{
 Check("https://www.apple.com/library/test/success.html","Success",cancel.Token),
 Check("https://www.gstatic.com/generate_204","",cancel.Token),
 Check("https://www.cloudflare.com/cdn-cgi/trace","ip=",cancel.Token)};
 while(checks.Count>0){
 var done=await Task.WhenAny(checks);
 if(await done){cancel.Cancel();return Link.Up();}
 checks.Remove(done);
 }
 return false;
 }}
  async Task<bool> Recheck(Relay r,Relay candidate,CancellationToken ct){
 var backup=new Relay{host=candidate.host,cc=candidate.cc,port=candidate.port,speed=candidate.speed,load=candidate.load};
 if(!await backup.Probe(ct)||!await backup.CheckTls(ct))return false;
 return IdleGuard.Better(book.Rate(r),book.Rate(backup));
 }
 async Task MonitorLink(Relay r,List<Relay> queue,int cursor,CancellationToken ct){
 long nextIdle=0,bytes=-1;bool prepared=false;Relay target=null;
 Task<bool> verify=null;
 var guard=new Stability();var elapsed=Stopwatch.StartNew();
 long gameCheck=0;long nextCheck=6500;int missing=0;
 Task<bool> check=null;Task refresh=null;
 using(var lifetime=CancellationTokenSource.CreateLinkedTokenSource(ct)){
 try{
 for(;;){
 await Task.Delay(125,ct);
 if(elapsed.ElapsedMilliseconds>=gameCheck||manual){
 gameCheck=elapsed.ElapsedMilliseconds+1500;
 bool pin=GameOpen();
 if(pin!=autoPinned){
 autoPinned=pin;manual=false;target=null;verify=null;
 pending=pin?"Игра запущена  ·  Автосмена заблокирована":mode==Twitch?"Twitch доступен · Скорость при подключении":RoutedMode?"При подключении · Epic Games и Discord доступны":"";
 ShowState("Подключено",r.host,true);
 }
 }
 if(autoPinned){
 manual=false;
 if(!Link.Up())throw new Exception("Связь потеряна. Смена VPN заблокирована.");
 continue;
 }
 if(manual)return;
 // An absent PPP adapter is a hard failure; a slow HTTP request is not.
 if(!Link.Up()){if(++missing>=2)return;continue;}
 missing=0;
 if(check==null && elapsed.ElapsedMilliseconds>=nextCheck)check=Healthy(lifetime.Token);
 if(check!=null&&check.IsCompleted){
 bool ok=await check;check=null;
 if(guard.Failed(ok))return;
 nextCheck=elapsed.ElapsedMilliseconds+(ok?6500:1200);
 if(ok)ShowState("Подключено",r.host+"   ·   "+elapsed.Elapsed.ToString(@"hh\:mm\:ss"),true);
 else ShowState("Проверка связи","Ждём подтверждения сбоя перед сменой сервера",true);
 }
  if(!prepared&&queue.Count>cursor+1){
 Link.Prepare(queue[cursor+1],ct);prepared=true;
 }
 if(!RoutedMode&&!scanning&&r.quickStart&&!upgradeUsed&&target==null&&queue.Count>cursor+1){
 upgradeUsed=true;
 target=queue.Skip(cursor+1).Where(x=>x.validated&&IdleGuard.Better(book.Rate(r),book.Rate(x))).OrderBy(x=>book.Rate(x)).FirstOrDefault();
 if(target!=null){pending="Быстрее: "+target.Country+"  ·  Ждём паузы";Invalidate();}
 }
 if(target!=null&&verify==null&&elapsed.ElapsedMilliseconds>=nextIdle){
 nextIdle=elapsed.ElapsedMilliseconds+10000;
 bool safe=IdleGuard.Safe();long now=safe?IdleGuard.Bytes():-1;
 if(IdleGuard.Quiet(bytes,now,safe)&&title=="Подключено"&&relays.Any(x=>x.Addr==target.Addr))
 verify=Recheck(r,target,lifetime.Token);
 bytes=now;
 }
 if(verify!=null&&verify.IsCompleted){
 bool ok=await verify;verify=null;
 if(ok&&title=="Подключено"&&IdleGuard.Quiet(bytes,IdleGuard.Bytes(),IdleGuard.Safe())&&Link.Up()){
 queue.Remove(target);queue.Insert(cursor+1,target);
 queue.Insert(cursor+2,r);
 upgradeUsed=true;manual=true;planned=true;return;
 }
 bytes=-1;nextIdle=elapsed.ElapsedMilliseconds+60000;
 }
 if(!udp&&!scanning&&DateTime.UtcNow>=next&&(refresh==null||refresh.IsCompleted)){refresh=UpdateList(lifetime.Token);if(expansion.IsCompleted)expansion=Expand(lifetime.Token);}
 }
 }finally{lifetime.Cancel();}
 }}
 bool scanning,upgradeUsed,planned;string pending="";
 List<Relay> Cached(){
 // Only recent catalog entries with a confirmed tunnel can bypass full discovery.
 var cached=book.Merge(new List<Relay>(),false,"");
 cached=Combine(cached,Regional());relays=cached;
 foreach(var r in cached){
 Quality q;
 if(!book.stats.TryGetValue(r.Addr,out q)||q.good<1||q.when<DateTime.UtcNow.AddDays(-7).Ticks){r.rank=double.MaxValue;continue;}
 r.rank=q.prior>0?q.prior*.75+Math.Max(1,q.ms)/140.0:Math.Max(1,q.ms)/35.0;
 }
 return cached.Where(r=>r.rank<double.MaxValue&&!cooldown.ContainsKey(r.host)).OrderBy(r=>book.Rate(r)).Take(5).ToList();
 }
 async Task<bool> Quick(Relay r,CancellationToken ct){
 using(var budget=CancellationTokenSource.CreateLinkedTokenSource(ct)){
 budget.CancelAfter(2900);
 try{return await r.Probe(budget.Token,true)&&await r.CheckTls(budget.Token);}
 catch(OperationCanceledException){ct.ThrowIfCancellationRequested();return false;}
 }}

 Rectangle sources=new Rectangle(282,11,131,31);
 string ProtonFile {get{return Path.Combine(dir,"proton.bin");}}
 List<Relay> Personal(){
 try{
 var data=ProtectedData.Unprotect(File.ReadAllBytes(ProtonFile),null,DataProtectionScope.CurrentUser);
 using(var reader=new BinaryReader(new MemoryStream(data))){
 var user=reader.ReadString();var password=reader.ReadString();var rows=new List<Relay>();
 while(reader.BaseStream.Position<reader.BaseStream.Length&&rows.Count<32){
 string name=reader.ReadString();
 rows.Add(UdpGate.Proton(reader.ReadString(),name,user,password));
 }
 return rows.GroupBy(x=>x.udpIp).Select(g=>g.First()).ToList();
 }
 }catch{return new List<Relay>();}
 }
 void SaveProton(string[] files,string user,string password){
 if(files.Length<1||files.Length>32)throw new FormatException();
 using(var ms=new MemoryStream())using(var writer=new BinaryWriter(ms)){
 writer.Write(user);writer.Write(password);
 foreach(string file in files){
 if(new FileInfo(file).Length>65536)throw new FormatException();
 string name=Path.GetFileName(file),text=File.ReadAllText(file);
 UdpGate.Proton(text,name,user,password);
 writer.Write(name);writer.Write(text);
 }
 writer.Flush();Directory.CreateDirectory(dir);
 var tmp=ProtonFile+"."+Guid.NewGuid().ToString("N");
 File.WriteAllBytes(tmp,ProtectedData.Protect(ms.ToArray(),null,DataProtectionScope.CurrentUser));
 if(File.Exists(ProtonFile))File.Replace(tmp,ProtonFile,null);else File.Move(tmp,ProtonFile);
 }}
 void Sources(){
 using(var f=new Form{Text="Jen Jen Link   ·   Источники",Icon=Icon,ClientSize=new Size(464,420),BackColor=BackColor,ForeColor=Color.White,Font=new Font("Segoe UI",10),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false})
 using(var pick=new OpenFileDialog{Filter="OpenVPN UDP|*.ovpn",Multiselect=true}){
 Action<string,int> label=(t,y)=>f.Controls.Add(new Label{Text=t,Left=20,Top=y,Width=428,Height=26});
 Func<string,int,int,Button> button=(t,x,y)=>{
 var b=new Button{Text=t,Left=x,Top=y,Width=205,Height=37,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(60,42,73),ForeColor=pink};
 f.Controls.Add(b);return b;};
 label("Без аккаунта · RiseupVPN, VPN Gate и VPNBook",18);
 label("В режиме SSTP доступен только VPN Gate.",44);
 label("Proton Free    ·    сохранено серверов "+Personal().Count,92);
 label("Windows → OpenVPN → UDP → Free server configs",119);
 var open=button("Сайт Proton",20,153);var files=button("Выбрать .ovpn",239,153);
 open.Click+=delegate{try{Process.Start("https://account.protonvpn.com/downloads");}catch{}};
 files.Click+=delegate{if(pick.ShowDialog(f)==DialogResult.OK)files.Text="Выбрано файлов "+pick.FileNames.Length;};
 label("Имя и пароль OpenVPN из раздела Account",210);
 var user=new TextBox{Left=20,Top=240,Width=205,UseSystemPasswordChar=true,AccessibleName="OpenVPN username"};
 var pass=new TextBox{Left=239,Top=240,Width=205,UseSystemPasswordChar=true,AccessibleName="OpenVPN password"};
 f.Controls.Add(user);f.Controls.Add(pass);
 label("Не вводите пароль от аккаунта Proton.",278);
 label("Windows зашифрует данные для этого пользователя.",304);
 var forget=button("Забыть Proton",20,357);
 forget.Enabled=File.Exists(ProtonFile);
 forget.Click+=delegate{try{File.Delete(ProtonFile);relays.Clear();f.Close();}catch{MessageBox.Show(f,"Не удалось удалить профиль.");}};
 button("Сохранить",239,357).Click+=delegate{
 try{SaveProton(pick.FileNames,user.Text.Trim(),pass.Text.Trim());relays.Clear();f.Close();}
 catch{MessageBox.Show(f,"Проверьте данные OpenVPN и файлы UDP Proton (от 1 до 32).");}};
 f.ShowDialog(this);
 }}
 List<Relay> books=new List<Relay>();
 DateTime refreshBooks;
 async Task<List<Relay>> LoadBook(CancellationToken ct,Action<Relay> offer,string preferred){
 if(DateTime.UtcNow<refreshBooks){books.ForEach(offer);return books;}
 var loaded=new List<Relay>();
 using(var limit=CancellationTokenSource.CreateLinkedTokenSource(ct)){
 limit.CancelAfter(8000);
 try{
 var html=await Fetch("https://www.vpnbook.com/freevpn/openvpn",5,limit.Token);
 var password=UdpGate.BookPassword(html);
 if(password.Length>0){
 var gate=new SemaphoreSlim(3);
 await Task.WhenAll(UdpGate.BookEntries(html).OrderByDescending(x=>Matches(x,preferred)).ThenByDescending(Europe).Select(async r=>{
 await gate.WaitAsync(limit.Token);
 try{
 string config=await Fetch("https://www.vpnbook.com/api/openvpn?hostname="+r.host+"&protocol=udp25000&ip="+r.udpIp,4,limit.Token);
 UdpGate.ConfigureBook(r,config,password);
 lock(loaded)loaded.Add(r);offer(r);
 }catch{}finally{gate.Release();}
 }));
 }
 }catch{}
 }
 ct.ThrowIfCancellationRequested();
 if(loaded.Count>0){books=loaded;refreshBooks=DateTime.UtcNow.AddMinutes(15);}
 else if(DateTime.UtcNow>refreshBooks.AddMinutes(15))books.Clear();
 return books;
 }

 // Riseup's LEAP API v3. Use only explicitly published OpenVPN UDP ports.
 public class RiseCatalog {public RiseGateway[] gateways {get;set;} public Dictionary<string,RiseCity> locations {get;set;}}
 public class RiseCity {public string country_code {get;set;}}
 public class RiseGateway {public string location {get;set;} public string host {get;set;} public string ip_address {get;set;} public RiseCapabilities capabilities {get;set;}}
 public class RiseCapabilities {public RiseTransport[] transport {get;set;}}
 public class RiseTransport {public string type {get;set;} public string[] protocols {get;set;} public string[] ports {get;set;}}
 public static List<Relay> RiseEntries(string json){
 var rows=new List<Relay>();
 try{
 var reader=new System.Web.Script.Serialization.JavaScriptSerializer{MaxJsonLength=524288,RecursionLimit=16};
 var doc=reader.Deserialize<RiseCatalog>(json);
 if(doc==null||doc.gateways==null||doc.locations==null)return rows;
 foreach(var entry in doc.gateways){
 IPAddress ip;RiseCity city;
 if(entry==null||entry.capabilities==null||entry.capabilities.transport==null||
 !Regex.IsMatch(entry.host??"",@"\Avpn[0-9]{1,4}-[a-z]{3,6}\.riseup\.net\z")||
 !IPAddress.TryParse(entry.ip_address,out ip)||!Relay.Public(ip)||ip.ToString()!=entry.ip_address||
 !doc.locations.TryGetValue(entry.location??"",out city)||city==null||!Regex.IsMatch(city.country_code??"",@"\A[A-Z]{2}\z"))continue;
 if(!entry.capabilities.transport.Any(x=>x!=null&&x.type=="openvpn"&&x.protocols!=null&&x.protocols.Contains("udp")&&x.ports!=null&&new[]{"1194","80","53"}.All(p=>x.ports.Contains(p))))continue;
 if(rows.Any(r=>r.host==entry.host||r.udpIp==entry.ip_address))continue;
 bool tcpOffered=entry.capabilities.transport.Any(x=>x!=null&&x.type=="openvpn"&&x.protocols!=null&&x.protocols.Contains("tcp")&&x.ports!=null&&x.ports.Contains("80"));
 rows.Add(new Relay{tcpPort=tcpOffered?80:0,host=entry.host,udpIp=entry.ip_address,cc=city.country_code,provider="RiseupVPN",port=1194,speed=50});
 if(rows.Count==64)break;
 }
 }catch(ArgumentException){}catch(InvalidOperationException){}
 return rows;
 }
 List<Relay> riseCache=new List<Relay>();
 DateTime nextRise;
 string riseCa,riseAuth;
 DateTime renewRise;
 async Task<List<Relay>> LoadRise(CancellationToken ct){
 if(DateTime.UtcNow<nextRise)return riseCache;
 using(var budget=CancellationTokenSource.CreateLinkedTokenSource(ct)){
 budget.CancelAfter(9000);
 try{
 const string api="https://api.black.riseup.net/3/";
 var rows=RiseEntries(await Fetch(api+"config/eip-service.json",5,budget.Token));
 if(rows.Count==0)throw new FormatException();
 if(riseCa==null)riseCa=await Fetch("https://black.riseup.net/ca.crt",4,budget.Token);
 if(riseAuth==null||DateTime.UtcNow>=renewRise){
 riseAuth=await Fetch(api+"cert",5,budget.Token);
 renewRise=DateTime.UtcNow.AddHours(1);
 }
 foreach(var r in rows)UdpGate.SetRise(r,riseCa,riseAuth);
 riseCache=rows;nextRise=DateTime.UtcNow.AddMinutes(15);
 }catch{
 ct.ThrowIfCancellationRequested();
 if(DateTime.UtcNow>=renewRise||DateTime.UtcNow>nextRise.AddMinutes(15))riseCache.Clear();
 }
 }
 return riseCache;
 }


 static List<Relay> Fair(IEnumerable<Relay> sorted){
 return sorted.GroupBy(r=>r.provider).SelectMany(g=>g.Select((r,i)=>new{r,i})).OrderBy(x=>x.i).Select(x=>x.r).ToList();
 }


 static double ProbeDelay(double[] delays,int i){return i>=0&&i<delays.Length?delays[i]:155;}
 static async Task<double> Estimate(Relay r,CancellationToken ct){
 var times=new List<long>();
 try{using(var p=new Ping()){
 for(int i=0;i<3;i++){
 ct.ThrowIfCancellationRequested();
 var response=await p.SendPingAsync(IPAddress.Parse(r.udpIp),480);
 if(response.Status==IPStatus.Success)times.Add(response.RoundtripTime);
 else if(i==0)break;
 }
 }}catch(PingException){}
 if(times.Count==0)return 145;
 return Math.Min(200,times.Average()+.5*(times.Max()-times.Min())+20*(3-times.Count));
 }
 static async void ObserveCatalog(Task<string> t){try{await t;}catch{}}
 static bool Matches(Relay r,string key){
 return key=="udp/"+r.host+(r.port==443?"":":"+r.port)||(r.tcpPort>0&&key=="tcp/"+r.host+(r.tcpPort==443?"":":"+r.tcpPort));
 }
 async Task<List<Relay>> RiseReady(CancellationToken ct,Action<Relay> offer){
 var result=await LoadRise(ct);
 result.ForEach(offer);
 return result;
 }
 async Task<List<Relay>> UdpList(CancellationToken ct,List<Relay> early=null){
 string preferred=early==null?null:RecentRoutes().FirstOrDefault();
 Action<Relay> offer=r=>{
 if(early==null||early.Count!=0||ct.IsCancellationRequested||!Matches(r,preferred))return;
 DateTime until;
 if(cooldown.TryGetValue(preferred,out until)&&until>DateTime.UtcNow)return;
 early.Add(preferred==r.Addr?r:r.TcpCopy());
 };
 if(UdpGate.Adapter()!=null||UdpGate.OtherClient())throw new Exception("Завершите другое соединение OpenVPN.");
 var extraTask=LoadBook(ct,offer,preferred);
 var riseTask=RiseReady(ct,offer);
 var personal=Personal().ToList();personal.ForEach(offer);
 string file=Path.Combine(dir,"udp.csv");
 string csv="";
 try{if(File.GetLastWriteTimeUtc(file)>DateTime.UtcNow.AddHours(-6)&&new FileInfo(file).Length<5000000)csv=File.ReadAllText(file);}catch{}
 var saved=UdpGate.Parse(csv);
 saved.ForEach(offer);
 // Cache only public records. No commands from a provider profile are executed.
 var archive=Path.Combine(dir,"udp-previous.csv");

 if(saved.Count==0||File.GetLastWriteTimeUtc(file)<DateTime.UtcNow.AddMinutes(-15)){
 try{
 var update=Fetch("https://www.vpngate.net/api/iphone/",saved.Count>0?4:20,ct);
 if(RoutedMode){
 await Task.WhenAny(update,Task.Delay(2500,ct));
 if(!update.IsCompleted){
 var others=Task.WhenAll(extraTask,riseTask);
 await Task.WhenAny(update,others);
 if(!update.IsCompleted&&others.Status==TaskStatus.RanToCompletion&&others.Result.Any(x=>x.Count>0)){
 ObserveCatalog(update);
 update=Task.FromResult("");
 }
 }
 }
 var updated=await update;
 var parsed=UdpGate.Parse(updated);
 if(parsed.Count>0){
 Directory.CreateDirectory(dir);
 if(saved.Count>0)File.Copy(file,archive,true);
 saved=parsed;
 saved.ForEach(offer);
 File.WriteAllText(file,updated);
 }
 }catch{ct.ThrowIfCancellationRequested();}
 }
 try{
 if(File.GetLastWriteTimeUtc(archive)>DateTime.UtcNow.AddHours(-6)&&new FileInfo(archive).Length<5000000){
 foreach(var extra in UdpGate.Parse(File.ReadAllText(archive))){
 if(saved.Any(x=>x.host==extra.host))continue;
 extra.old=true;saved.Add(extra);
 }
 }
 }catch{}
 var list=saved.GroupBy(x=>x.udpIp).Select(g=>g.First()).ToList();
 list.AddRange(personal);list.AddRange(await extraTask);list.AddRange(await riseTask);
 foreach(var x in list){
 x.rank=150+(x.old?20:0)+Math.Min(32,x.load*.1)+90/Math.Sqrt(Math.Max(1,x.speed));
 Quality q;
 if(book.stats.TryGetValue(x.Addr,out q)&&q.good>0)x.rank-=32;
 if(udp&&Gaming)x.rank+=RegionalBias(x);
 }
 var shortList=Fair(list.OrderBy(r=>book.Rate(r)-((Gaming?Near(r):Europe(r))?40:0))).Take(24).ToList();
 var delay=mode==Twitch?new double[0]:await Task.WhenAll(shortList.Select(r=>Estimate(r,ct)));
 ct.ThrowIfCancellationRequested();
 foreach(var r in list){int i=shortList.IndexOf(r);r.rank+=ProbeDelay(delay,i);}
 relays=list;pool="UDP · Источников "+list.Select(x=>x.provider).Distinct().Count();
 Invalidate();
 if(list.Count==0)throw new Exception("Нет совместимых серверов UDP. Выберите SSTP.");
 return list;
 }
 async Task Discover(List<Relay> queue,bool warm,CancellationToken ct){
 scanning=true;
 try{
 if(udp){
 ShowState(RoutedMode?"Выбираем маршрут":"Загружаем UDP","Сравниваем доступные источники");
 var available=await UdpList(ct,RoutedMode?queue:null);
 if(RoutedMode){
 var rest=FullQueue(available);
 if(queue.Count>0)rest=Reserve(queue[0],rest);
 queue.AddRange(rest);
 }else queue.AddRange(Fair(available.Where(x=>!cooldown.ContainsKey(x.host)||cooldown[x.host]<DateTime.UtcNow).OrderBy(x=>book.Rate(x)-(Europe(x)?40:0))));
 return;
 }
 var seen=new HashSet<string>();
 if(warm){
 var recent=Cached();
 if(recent.Count>0){
 pool="Быстрый старт";
 ShowState("Быстрый старт","Проверяем ранее работавшие серверы");
 var tasks=recent.Select(r=>Quick(r,ct)).ToArray();
 for(int i=0;i<recent.Count;i++){
 bool ok=await tasks[i];ct.ThrowIfCancellationRequested();
 if(!ok)continue;
 var r=recent[i];r.quickStart=true;seen.Add(r.host);queue.Add(r);answered++;Invalidate();
 }
 }}
 if(queue.Count==0)ShowState("Обновляем список","Загружаем публичные адреса VPN Gate");
 await UpdateList(ct);ct.ThrowIfCancellationRequested();
 if(expansion.IsCompleted && (queue.Count>0||relays.Count==0))expansion=Expand(ct);
 var candidates=relays.Where(x=>!seen.Contains(x.host)).Where(r=>!cooldown.ContainsKey(r.host)||cooldown[r.host]<DateTime.UtcNow).GroupBy(r=>r.cc).SelectMany(group=>group.OrderBy(r=>r.extra).ThenByDescending(r=>r.speed/(1+r.load*.1)).Select((r,i)=>new{r,i})).OrderBy(x=>x.i).Select(x=>x.r).ToList();
 var ready=new List<Relay>();
 candidates=candidates.Where(r=>!r.extra).Take(84).ToList();
 bool extended=false;
 for(int i=0;;i+=12){
 if(i>=candidates.Count&&!extended){
 extended=true;
 if(expansion.IsCompleted)expansion=Expand(ct);
 if(candidates.Count==0&&relays.Count==0)await Task.WhenAny(expansion,Task.Delay(12000,ct));
 var rng=new Random();
 var more=relays.Where(r=>r.extra&&!seen.Contains(r.host)&&(!cooldown.ContainsKey(r.host)||cooldown[r.host]<DateTime.UtcNow)).ToList();
 i=candidates.Count;
 candidates.AddRange(more.Where(Europe).OrderBy(r=>rng.Next()).Take(12)
 .Concat(more.OrderBy(r=>rng.Next())).Distinct().Take(24));
 }
 if(i>=candidates.Count)break;
 ct.ThrowIfCancellationRequested();
 if(queue.Count==0)ShowState("Измеряем отклик",Math.Min(i+12,candidates.Count)+" из "+candidates.Count+"   ·   Три замера с этого компьютера");
 var batch=candidates.Skip(i).Take(12).ToArray();
 var ok=await Task.WhenAll(batch.Select(r=>r.Probe(ct)));ct.ThrowIfCancellationRequested();
 for(int j=0;j<ok.Length;j++)if(ok[j]){ready.Add(batch[j]);answered++;}
 ct.ThrowIfCancellationRequested();Invalidate();
 // Release the first TLS-verified candidate without waiting for the full scan.
 if(queue.Count==0&&ready.Count>0){
 var early=ready.OrderBy(r=>book.Rate(r)).Take(4).ToArray();
 await Task.WhenAll(early.Select(r=>r.CheckTls(ct)));
 ct.ThrowIfCancellationRequested();
 ready.RemoveAll(r=>early.Contains(r)&&!r.validated);
 var first=early.Where(r=>r.validated).OrderBy(r=>book.Rate(r)).FirstOrDefault();
 if(first!=null){first.quickStart=true;queue.Add(first);ready.Remove(first);if(expansion.IsCompleted)expansion=Expand(ct);}
 }
 }

  ready=ready.OrderBy(r=>book.Rate(r)).ToList();
 if(queue.Count==0)ShowState("Проверяем резерв","Проверка сертификатов и времени отклика");
 var shortlist=ready.Take(12).ToArray();
 var valid=await Task.WhenAll(shortlist.Select(r=>r.validated?Task.FromResult(true):r.CheckTls(ct)));
 ct.ThrowIfCancellationRequested();
 ready=shortlist.Where((r,i)=>valid[i]).OrderBy(r=>book.Rate(r)).Concat(ready.Skip(12).Where(r=>!r.old)).ToList();
 ct.ThrowIfCancellationRequested();
 queue.AddRange(ready);
 }finally{if(!ct.IsCancellationRequested){scanning=false;Invalidate();}}
 }

 static readonly string[] Regions={"Обычный VPN","Европа","Другая игра","США · Восток","США · Центр","США · Запад","Бразилия","Азия","Океания","Ближний Восток","Авто · напрямую или VPN","Игра + VPN","Всегда через VPN","Twitch · 2K"};
 static readonly string[] Zones={"","de fr gb","","va oh","tx ia mx","ncal or","sao","tok","syd","bah mum il"};
 bool installing;
 async void OfferUdp(){
 if(installing||run!=null)return;
 if(MessageBox.Show(this,"Установить OpenVPN Community и сетевой драйвер TAP через Windows Package Manager? Потребуется разрешение администратора. OpenVPN устанавливается отдельно и останется после удаления Jen Jen Link.","Подключение UDP",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
 installing=true;
 ShowState("Установка OpenVPN","Подтвердите запрос Windows на установку драйвера");
 try{
 var winget=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Microsoft\WindowsApps\winget.exe");
 using(var child=Process.Start(new ProcessStartInfo(winget,"install --id OpenVPNTechnologies.OpenVPN --exact --source winget --disable-interactivity"){UseShellExecute=true,WindowStyle=ProcessWindowStyle.Normal})){
 await Task.Run(()=>child.WaitForExit());
 }
 }catch{}finally{installing=false;}
 if(IsDisposed)return;
 udp=File.Exists(UdpGate.Engine);
 ShowState(udp?"UDP готов":"Проверьте OpenVPN",udp?"Нажмите «Подключиться»":"Установите OpenVPN Community со службой и TAP-Windows6.");
 }


 bool udp=File.Exists(UdpGate.Engine);
 Rectangle protocol=new Rectangle(296,395,186,45);
 bool autoPinned;
 bool usingTcp;
 string PreferredFile {get{return Path.Combine(dir,mode==Twitch?"twitch-routes.txt":"full-routes.txt");}}
 List<string> RecentRoutes(){
 var saved=new List<string>();var scores=new Dictionary<string,int>();
 try{
 foreach(var row in File.ReadLines(PreferredFile).Take(8)){
 var pair=row.Split('|');long ticks;
 int score=0;
 if((mode==Twitch?pair.Length==3&&int.TryParse(pair[2],out score)&&score>0&&score<=1000:pair.Length==2)&&long.TryParse(pair[1],out ticks)&&ticks>=DateTime.UtcNow.AddDays(-3).Ticks&&ticks<=DateTime.UtcNow.Ticks)
 {saved.Add(pair[0]);scores[pair[0]]=score;}
 }
 }catch{}
 return saved.OrderByDescending(x=>scores[x]).ToList();
 }
 void RecordRoute(Relay r,bool ok){
 if(!RoutedMode||!udp)return;
 try{
 Directory.CreateDirectory(dir);
 var lines=new List<string>();
 if(ok)lines.Add(r.Addr+"|"+DateTime.UtcNow.Ticks+(mode==Twitch?"|"+streamScore:""));
 if(File.Exists(PreferredFile))lines.AddRange(File.ReadLines(PreferredFile).Take(8).Where(x=>!x.StartsWith(r.Addr+"|")).Take(7));
 File.WriteAllLines(PreferredFile,lines);
 }catch{}
 }
 static List<Relay> Alternate(List<Relay> primary,List<Relay> backup,List<string> saved){
 var routes=new List<Relay>();
 foreach(var key in saved){
 var found=primary.Concat(backup).FirstOrDefault(x=>x.Addr==key);
 if(found!=null){routes.Add(found);break;}
 }
 var firstTcp=routes.Count>0&&routes[0].tcp;
 var left=(firstTcp?backup:primary).Where(x=>!routes.Contains(x)).ToList();
 var right=(firstTcp?primary:backup).Where(x=>!routes.Contains(x)).ToList();
 if(routes.Count>0){var tmp=left;left=right;right=tmp;}
 for(int i=0;i<Math.Max(left.Count,right.Count);i++){
 if(i<left.Count)routes.Add(left[i]);
 if(i<right.Count)routes.Add(right[i]);
 }
 return routes;
 }
 static List<Relay> Reserve(Relay first,List<Relay> all){
 var others=all.Where(r=>r.Addr!=first.Addr).ToList();
 var opposite=others.Where(r=>r.tcp!=first.tcp).ToList();
 if(opposite.Count>1&&opposite[0].host==first.host){
 var independent=opposite.FirstOrDefault(r=>r.host!=first.host&&!string.IsNullOrEmpty(r.provider)&&r.provider!=first.provider);
 if(independent!=null){opposite.Remove(independent);opposite.Insert(0,independent);}
 }
 return Alternate(opposite,others.Where(r=>r.tcp==first.tcp).ToList(),new List<string>());
 }
 List<Relay> FullQueue(List<Relay> list){
 var saved=RecentRoutes();
 Func<Relay,double> cost=r=>{
 int at=saved.IndexOf(r.Addr);
 return book.Rate(r)-(Europe(r)?40:0)-(at<0?0:Math.Max(0,50-at*8));
 };
 Func<Relay,bool> eligible=r=>!cooldown.ContainsKey(r.Addr)||cooldown[r.Addr]<=DateTime.UtcNow;
 var prim=Fair(list.Where(eligible).OrderBy(cost));
 var backup=Fair(list.Where(r=>r.tcpPort!=0).Select(r=>r.TcpCopy()).Where(eligible).OrderBy(cost));
 return Alternate(prim,backup,saved);
 }


 const int Twitch=13;
 const string TwitchHint="Автоподбор для 1440p · от 15 Мбит/с";
 bool RoutedMode {get{return mode==Full||mode==Twitch;}}
 int streamScore,streamTests;
 string streamMean="—",streamLow="—";
 static int VideoScore(double average,double low){
 if(!(average>=15&&low>=10&&low<=average)||double.IsInfinity(average))return 0;
 return (int)Math.Round(10*(.4*Math.Min(100,average)+.6*Math.Min(100,low)));
 }
 static async Task<double[]> StreamTest(string host,string path,bool speed,CancellationToken ct){
 try{
 var dns=Dns.GetHostAddressesAsync(host);
 if(await Task.WhenAny(dns,Task.Delay(3000,ct))!=dns)return null;
 var ip=(await dns).FirstOrDefault(a=>Relay.Public(a)&&Routed(a));
 if(ip==null||!Link.Up()||ct.IsCancellationRequested)return null;
 using(var c=new TcpClient(AddressFamily.InterNetwork))
 using(ct.Register(()=>c.Close())){
 await c.ConnectAsync(ip,443);
 using(var tls=new System.Net.Security.SslStream(c.GetStream(),false)){
 await tls.AuthenticateAsClientAsync(host,null,System.Security.Authentication.SslProtocols.Tls12,false);
 var req=Encoding.ASCII.GetBytes("GET "+path+" HTTP/1.1\r\nHost: "+host+"\r\nUser-Agent: JenJenLink/0.13.0\r\nAccept-Encoding: identity\r\nConnection: close\r\n\r\n");
 await tls.WriteAsync(req,0,req.Length,ct);
 var buf=new byte[32768];int used=0,end=-1;
 string header="";
 while(used<buf.Length){
 int n=await tls.ReadAsync(buf,used,buf.Length-used,ct);
 if(n==0)return null;
 used+=n;header=Encoding.ASCII.GetString(buf,0,used);
 end=header.IndexOf("\r\n\r\n",StringComparison.Ordinal);
 if(end>=0)break;
 }
 if(end<0||!header.StartsWith("HTTP/1.1 200 ")||!Routed(ip)||!Link.Up())return null;
 header=header.Substring(0,end);
 if(!speed)return Regex.IsMatch(header,@"(?im)^content-type:\s*"+(host=="www.twitch.tv"?"text/html":"image/"))?new double[0]:null;
 if(!Regex.IsMatch(header,@"(?im)^content-length: *6000000\r?$"))return null;
 int bytes=used-end-4;
 var watch=Stopwatch.StartNew();
 double prev=0,low=double.MaxValue;
 for(int i=1;i<=3;i++){
 while(bytes<i*2000000){
 int n=await tls.ReadAsync(buf,0,Math.Min(buf.Length,i*2000000-bytes),ct);
 if(n==0)return null;
 bytes+=n;
 }
 var now=watch.Elapsed.TotalSeconds;
 low=Math.Min(low,16/Math.Max(0.001,now-prev));prev=now;
 }
 if(!Routed(ip)||!Link.Up())return null;
 double mean=48/Math.Max(.003,prev);
 return new[]{mean,Math.Min(mean,low)};
 }
 }
 }catch{return null;}
 }
 async Task<bool> CheckStream(CancellationToken ct){
 streamMean=streamLow="—";streamScore=0;
 ShowState("Проверяем Twitch","Сайт и сеть доставки Twitch");
 using(var limit=CancellationTokenSource.CreateLinkedTokenSource(ct)){
 limit.CancelAfter(6500);
 var answers=await Task.WhenAll(StreamTest("www.twitch.tv","/",false,limit.Token),StreamTest("static-cdn.jtvnw.net","/emoticons/v2/25/default/dark/3.0",false,limit.Token));
 ct.ThrowIfCancellationRequested();
 if(answers.Any(x=>x==null)||!Link.Up())return false;
 }
 ShowState("Замер скорости","Для 1440p · тест загрузки до 6 МБ");
 using(var limit=CancellationTokenSource.CreateLinkedTokenSource(ct)){
 limit.CancelAfter(9000);
 streamTests++;
 var speed=await StreamTest("speed.cloudflare.com","/__down?bytes=6000000",true,limit.Token);
 ct.ThrowIfCancellationRequested();
 if(speed==null)return false;
 streamMean=speed[0].ToString("0.0");streamLow=speed[1].ToString("0.0");
 streamScore=VideoScore(speed[0],speed[1]);
 Invalidate();
 return streamScore>0&&Link.Up();
 }
 }
 const int Full=12;
 const string FullHint="Сначала подключите VPN, затем запустите Fortnite";
 static int SavedMode(string[] lines){
 int n;
 if(lines==null||lines.Length==0||!int.TryParse(lines[0],out n)||n<0||n>=Regions.Length)return Full;
 if(n==2&&(lines.Length<2||!ValidHost(lines[1])))return Full;
 return n;
 }
 static async Task<bool> ServiceTls(string name,CancellationToken ct){
 try{
 if(!Link.Up())return false;
 var dns=Dns.GetHostAddressesAsync(name);
 if(await Task.WhenAny(dns,Task.Delay(3500,ct))!=dns)return false;
 var ip=(await dns).FirstOrDefault(a=>Relay.Public(a)&&Routed(a));
 if(ip==null||ct.IsCancellationRequested||!Link.Up())return false;
 using(var socket=new TcpClient(AddressFamily.InterNetwork)){
 var connect=socket.ConnectAsync(ip,443);
 if(await Task.WhenAny(connect,Task.Delay(3500,ct))!=connect)return false;
 await connect;
 using(var tls=new System.Net.Security.SslStream(socket.GetStream(),false)){
 var auth=tls.AuthenticateAsClientAsync(name,null,System.Security.Authentication.SslProtocols.Tls12,false);
 if(await Task.WhenAny(auth,Task.Delay(4000,ct))!=auth)return false;
 await auth;
 return Link.Up()&&Routed(ip)&&tls.IsAuthenticated;
 }
 }
 }catch{return false;}
 }
 async Task<bool> CheckApps(CancellationToken ct){
 if(!RoutedMode)return true;
 ShowState("Проверяем VPN","Epic Games и Discord · До запуска игры");
 for(int n=0;n<2;n++){
 var checks=await Task.WhenAll(ServiceTls("www.epicgames.com",ct),ServiceTls("discord.com",ct));
 ct.ThrowIfCancellationRequested();
 if(checks.All(x=>x))return true;
 if(!Link.Up())break;
 }
 return false;
 }


 int mode=Full;
 bool Gaming {get{return mode!=0&&!RoutedMode;}}
 string custom="",loss="—";
 Rectangle modeButton=new Rectangle(60,279,400,28);
 string ModeName {get{return RoutedMode?Regions[mode]:mode==0?"Обычный VPN":mode!=2?"Fortnite  ·  "+Regions[mode]:"Игра  ·  "+custom;}}
 void PickMode(){
 var menu=new ContextMenuStrip{BackColor=Hex("30283F"),ForeColor=Color.White,ShowImageMargin=false};
 menu.Items.Add(Regions[Full],null,delegate{SetMode(Full);});
 menu.Items.Add(Regions[Twitch],null,delegate{SetMode(Twitch);});
 menu.Items.Add("Обычный VPN",null,delegate{SetMode(0);});
 menu.Items.Add("Fortnite  ·  Игра + VPN",null,delegate{SetMode(Split);});
 menu.Items.Add("Fortnite  ·  Авто · напрямую или VPN",null,delegate{SetMode(Smart);});
 for(int k=1;k<Smart;k++){
 if(k==2)continue;
 int n=k;
 menu.Items.Add("Fortnite  ·  "+Regions[n],null,delegate{SetMode(n);});
 }
 menu.Items.Add("Другая игра  ·  указать адрес…",null,delegate{
 using(var f=new Form{Text="Контрольный сервер игры",ClientSize=new Size(400,120),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=BackColor,ForeColor=Color.White}){
 var t=new TextBox{Left=16,Top=40,Width=365,Text=custom};
 var ok=new Button{Text="Выбрать",Left=276,Top=75,Width=105,DialogResult=DialogResult.OK,ForeColor=Color.Black,BackColor=pink};
 f.Controls.Add(new Label{Left=16,Top=13,Width=380,Text="Публичный адрес для ping от издателя игры, без порта"});
 f.Controls.Add(t);f.Controls.Add(ok);f.AcceptButton=ok;
 if(f.ShowDialog(this)==DialogResult.OK){
 if(!ValidHost(t.Text.Trim())){MessageBox.Show("Укажите домен или публичный IPv4.");return;}
 custom=t.Text.Trim();SetMode(2);
 }
 }});
 menu.Show(this,new Point(110,305));
 }
 static bool ValidHost(string host){
 IPAddress ip;
 if(IPAddress.TryParse(host,out ip))return ip.AddressFamily==AddressFamily.InterNetwork&&Relay.Public(ip);
 return host.Length<=253&&host.Contains(".")&&Regex.IsMatch(host,@"\A[a-zA-Z0-9.-]+\z")&&Uri.CheckHostName(host)==UriHostNameType.Dns;
 }
 void SetMode(int m){
 if(run!=null)return;
 streamMean=streamLow="—";mode=m;if(mode==Split)udp=File.Exists(UdpGate.Engine);
 try{Directory.CreateDirectory(dir);File.WriteAllLines(Path.Combine(dir,"mode.txt"),new[]{mode.ToString(),custom});}catch{}
 ShowState("Готово к подключению",mode==Twitch?TwitchHint:RoutedMode?FullHint:mode==Split?SplitHint:mode==Smart?"Проверим регионы. Если нужно, подключим VPN.":Gaming?"IP будет меняться. Дождитесь окончания подбора.":"Выберем сервер с учётом скорости и стабильности");
 }
 static bool GameOpen(){
 try{
 bool found=false;
 foreach(var p in Process.GetProcesses())using(p){
 if(!found&&Regex.IsMatch(p.ProcessName,@"^(Fortnite|VALORANT|cs2$|dota2$|r5apex|Overwatch|GTA5|RocketLeague|Minecraft|RobloxPlayer|League of Legends|TslGame)",RegexOptions.IgnoreCase))found=true;
 }
 return found;
 }catch{return true;}
 }
 [System.Runtime.InteropServices.DllImport("iphlpapi.dll")]
 static extern uint GetBestInterface(uint ip,out uint index);
 public static bool Routed(IPAddress ip){
 uint index;
 return GetBestInterface(BitConverter.ToUInt32(ip.GetAddressBytes(),0),out index)==0&&NetworkInterface.GetAllNetworkInterfaces().Any(n=>n.Name==Link.Name&&n.OperationalStatus==OperationalStatus.Up&&n.GetIPProperties().GetIPv4Properties().Index==index);
 }
 class RouteResult{
 public Relay relay;
 public double ping,jitter,missing,score;
 public string region; public List<long> raw;
 }
 static RouteResult Grade(List<long> samples,int total){
 if(total<1||samples.Count<total/2+1)return null;
 samples.Sort();
 double med=(samples[(samples.Count-1)/2]+samples[samples.Count/2])/2.0,j=samples.Last()-samples.First(),lost=100.0*(total-samples.Count)/total;
 return new RouteResult{raw=samples,ping=med,jitter=j,missing=lost,score=med+j*.65+lost*4};
 }
 async Task<RouteResult> Measure(string host,CancellationToken ct,bool direct=false,int count=24,List<long> observed=null){
 try{
 var dns=Dns.GetHostAddressesAsync(host);
 if(await Task.WhenAny(dns,Task.Delay(2500,ct))!=dns)return null;
 var ip=(await dns).FirstOrDefault(Relay.Public);
 if(ip==null)return null;
 var samples=observed??new List<long>();
 using(var p=new Ping()){
 for(int i=0;i<count;i++){
 ct.ThrowIfCancellationRequested();
 if(!direct&&!Routed(ip))return null;
 try{var reply=await p.SendPingAsync(ip,850);if(reply.Status==IPStatus.Success&&ip.Equals(reply.Address))samples.Add(reply.RoundtripTime);}catch(PingException){}
 await Task.Delay(count==50?700:count>8?420:520,ct);if(i==3&&samples.Count==0&&observed==null)return null;
 }}
 if(!direct&&!Routed(ip))return null;
 var result=Grade(samples,count);
 if(result!=null)result.region=mode!=2?host.Split('.')[0].Substring(5).ToUpperInvariant():"Игра";
 return result;
 }catch(OperationCanceledException){throw;}catch{return null;}
 }
 bool Near(Relay r){
 switch(RegionIndex){
 case 1:return Europe(r);
 case 3:case 4:case 5:return r.cc=="US"||r.cc=="CA"||r.cc=="MX";
 case 6:return r.cc=="BR";
 case 7:return r.cc=="JP"||r.cc=="KR";
 case 8:return r.cc=="AU"||r.cc=="NZ";
 case 9:return r.cc=="IL"||r.cc=="BH"||r.cc=="IN"||r.cc=="AE";
 default:return false;
 }}
 async Task<bool> ConnectGame(Relay r,CancellationToken ct){
 if(GameOpen()||Link.AnyUp())return false;
 Link.Prepare(r,ct);
 int code=await Link.Dial(r,ct);
 ct.ThrowIfCancellationRequested();
 if(code!=0)return false;
 if(udp)answered++;
 for(int i=0;i<25&&!Link.Up();i++)await Task.Delay(100,ct);
 return await Healthy(ct)||await Healthy(ct);
 }

 readonly List<int> chart=new List<int>();
 void DrawGraph(Graphics g){
 Txt(g,"Пинг · мс",13,muted,33,561,82,true);
 int max=Math.Max(50,chart.Count==0?0:chart.Max());
 using(var pen=new Pen(mint,2))using(var absent=new SolidBrush(pink)){
 for(int i=0;i<chart.Count;i++){
 int x=480-(chart.Count-1-i)*6;
 if(chart[i]<0)g.FillEllipse(absent,x-2,575,4,4);
 else{
 int y=581-chart[i]*30/max;
 g.DrawEllipse(pen,x-1,y-1,2,2);
 if(i>0&&chart[i-1]>=0)g.DrawLine(pen,x-6,581-chart[i-1]*30/max,x,y);
 }
 }}
 }
 Dictionary<string,double> history=new Dictionary<string,double>();
 string GameFile {get{return Path.Combine(dir,"game-"+RegionIndex+".txt");}}
 void ReadHistory(){
 history.Clear();
 if(mode==2)return;
 try{
 foreach(string row in File.ReadLines(GameFile).Take(300)){
 var a=row.Split('|');long when;double val;
 if(a.Length==3&&long.TryParse(a[2],out when)&&when>DateTime.UtcNow.AddDays(-7).Ticks&&double.TryParse(a[1],NumberStyles.Float,CultureInfo.InvariantCulture,out val)&&val>=0&&val<=5000)
 history[a[0]]=val;
 }
 }catch{}
 }
 double RegionalBias(Relay r){
 double val;
 return history.TryGetValue(r.Addr,out val)?Math.Max(-20,Math.Min(35,(val-100)*.25)):0;
 }
 void Remember(Relay r,RouteResult point){
 if(mode==2)return;
 double avg;
 history[r.Addr]=history.TryGetValue(r.Addr,out avg)?.75*avg+.25*point.score:point.score;
 try{
 Directory.CreateDirectory(dir);
 var rows=new List<string>{r.Addr+"|"+history[r.Addr].ToString(CultureInfo.InvariantCulture)+"|"+DateTime.UtcNow.Ticks};
 if(File.Exists(GameFile))rows.AddRange(File.ReadLines(GameFile).Where(x=>!x.StartsWith(r.Addr+"|")).Take(299));
 File.WriteAllLines(GameFile,rows);
 }catch{}
 }
 static string[] ParseRegions(string data){
 var lines=data.Trim().Split('\n');
 if(lines.Length!=8)return null;
 var mapped=(string[])Zones.Clone();
 for(int i=0;i<8;i++){
 var value=lines[i].Trim();
 if(!Regex.IsMatch(value,@"\A[a-z]{2,6}( [a-z]{2,6}){0,4}\z"))return null;
 mapped[i==0?1:i+2]=value;
 }
 return mapped;
 }

 const int Split=11;
 bool splitLive;
 string splitTarget;
 RouteResult splitBase;
 const string SplitHint="Fortnite напрямую, если лучше · Остальные через VPN";
 static int PrimaryInterface(){
 uint first,second;
 if(GetBestInterface(BitConverter.ToUInt32(IPAddress.Parse("1.1.1.1").GetAddressBytes(),0),out first)!=0||
 GetBestInterface(BitConverter.ToUInt32(IPAddress.Parse("149.112.112.112").GetAddressBytes(),0),out second)!=0||first!=second)return -1;
 var n=NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(x=>x.OperationalStatus==OperationalStatus.Up&&x.Supports(NetworkInterfaceComponent.IPv4)&&
 (x.NetworkInterfaceType==NetworkInterfaceType.Ethernet||x.NetworkInterfaceType==NetworkInterfaceType.Wireless80211)&&x.GetIPProperties().GetIPv4Properties().Index==first&&x.GetIPProperties().GatewayAddresses.Any(g=>g.Address.AddressFamily==AddressFamily.InterNetwork));
 return n==null?-1:(int)first;
 }
 static bool PreferGameVpn(RouteResult vpn,RouteResult plain){
 if(plain==null||!Playable(vpn,plain))return false;
 // A clean path may trade a small amount of latency for fewer missed replies.
 return vpn.score+5<=plain.score||(plain.missing>0&&vpn.ping<=plain.ping+25&&vpn.jitter<=25);
 }
 async Task SplitWork(CancellationToken ct){
 if(GameOpen())throw new Exception("Запустите подбор до открытия игры.");
 if(!udp||!File.Exists(UdpGate.Engine))throw new Exception("Для разделения выберите OpenVPN / UDP.");
 int lan=PrimaryInterface();
 if(lan<0||SplitRoute.Routed()||UdpGate.OtherClient()||UdpGate.Adapter()!=null)throw new Exception("Нужен прямой Ethernet или Wi-Fi без другого VPN.");
 ShowState("Готовим разделение","Проверяем sing-box · При первом запуске загрузка с GitHub");
 await SplitRoute.Ensure(ct);
 splitBase=null;splitTarget=null;
 await Targets(ct);
 ct.ThrowIfCancellationRequested();
 if(splitBase==null)throw new Exception("Нет устойчивых ответов Epic. Повторите позже.");
 var list=await UdpList(ct);
 var candidates=Fair(list.OrderBy(r=>book.Rate(r)-(Near(r)?40:RegionIndex==9&&Europe(r)?25:0))).Take(8);
 int attempts=0;
 foreach(var r in candidates){
 ct.ThrowIfCancellationRequested();
 if(PrimaryInterface()!=lan)throw new Exception("Изменилась сеть. Запустите подбор заново.");
 if(!await StartCandidate(r,"VPN "+(++attempts),ct))continue;
 if(GameOpen())await StopForSearch(ct);
 ShowState("Сравниваем маршруты",splitBase.region+" · Напрямую "+splitBase.ping+" мс · "+r.provider);
 var tunnel=await Measure(splitTarget,ct);
 bool via=PreferGameVpn(tunnel,splitBase);
 if(via){
 tunnel=await Measure(splitTarget,ct,false,50);
 via=PreferGameVpn(tunnel,splitBase);
 }
 ct.ThrowIfCancellationRequested();
 if(GameOpen())await StopForSearch(ct);
 if(!via&&splitBase.missing>0&&attempts<Math.Min(4,list.Count)){
 pending="Есть пропуски · Сравним другой VPN";
 await StopForSearch(ct);continue;
 }
 if(!via){
 ShowState("Разделяем трафик","Подтвердите запрос Windows до запуска игры");
 var nic=UdpGate.Adapter();
 if(nic==null)throw new Exception("VPN отключился.");
 await SplitRoute.Start(lan,nic.GetIPProperties().GetIPv4Properties().Index,ct);
 if(!SplitRoute.Active||!await Healthy(ct)){
 await SplitRoute.Stop();
 await StopForSearch(ct);continue;
 }
 }
 var point=via?tunnel:splitBase;
 lag=point.ping+" мс";spread=point.jitter+" мс";loss=point.missing.ToString("0.#")+"%";
 location=via?"Fortnite через VPN":"Fortnite напрямую";
 splitLive=true;
 string state="Discord и браузер · "+r.provider+" · "+r.Country;
 pending=(point.missing>0?"Есть пропуски · ":"До игры · ")+point.region+" · "+Regions[chosen]+" · "+(via?"Общий VPN":"Раздельно");
 ShowState("Подключено",state,true);
 var guard=new Stability();
 for(int tick=1;;tick++){
 await Task.Delay(1000,ct);
 if(!Link.Up()||(!via&&!SplitRoute.Active))throw new Exception("VPN отключён. Возможен прямой трафик.");
 if(tick%15==0){
 bool ok=await Healthy(ct);
 bool failed=guard.Failed(ok);
 if(failed&&!GameOpen())break;
 ShowState("Подключено",ok?state:"VPN не отвечает · Проверьте соединение",true);
 }
 }
 splitLive=false;
 await SplitRoute.Stop();
 await StopForSearch(ct);
 }
 throw new Exception("Нет доступного VPN. Повторите попытку позже.");
 }


 const int Smart=10;
 int chosen=1;
 int RegionIndex {get{return mode==Smart||mode==Split?chosen:mode;}}
 bool directReady;
 static bool GoodDirect(RouteResult r){
 return r!=null&&r.raw!=null&&r.raw.Count==50&&r.missing==0&&r.ping<=90&&r.jitter<=25;
 }
 static bool Improves(RouteResult r,RouteResult baseline){
 return Playable(r,baseline)&&(baseline==null||baseline.missing>0||r.score+5<=baseline.score);
 }
 async Task<string[]> BestRegion(string[] regions,CancellationToken ct){
 if(UdpGate.OtherClient()||UdpGate.Adapter()!=null)throw new Exception("Завершите другое соединение OpenVPN.");
 ShowState("Проверяем регионы",mode==Split?"До запуска игры дождитесь подключения VPN.":"Сначала без VPN. При плохой связи начнётся подбор VPN.");
 var places=Enumerable.Range(1,regions.Length-1).Where(i=>i!=2)
 .SelectMany(i=>regions[i].Split(' ').Select(code=>new {index=i,host="ping-"+code+".ds.on.epicgames.com"}))
 .GroupBy(x=>x.host).Select(g=>g.First()).ToArray();
 var quick=await Task.WhenAll(places.Select(x=>Measure(x.host,ct,true,5)));
 ct.ThrowIfCancellationRequested();
 var shortlist=Enumerable.Range(0,places.Length).Where(i=>quick[i]!=null).OrderBy(i=>quick[i].score).Take(4).ToArray();
 if(shortlist.Length==0)throw new Exception("Нет ответов Epic. Выберите регион Fortnite вручную.");
 if(GameOpen())throw new Exception("Игра открыта. Подбор остановлен.");
 ShowState("Проверяем стабильность","По 50 запросов к лучшим площадкам Epic");
 pending="Ответили "+quick.Count(x=>x!=null)+" из "+places.Length+" площадок  ·  VPN выключен";
 var tested=await Task.WhenAll(shortlist.Select(i=>Measure(places[i].host,ct,true,50)));
 ct.ThrowIfCancellationRequested();
 if(!tested.Any(GoodDirect)){
 var retry=Enumerable.Range(0,tested.Length).Where(k=>tested[k]!=null&&tested[k].ping<=90&&tested[k].missing<=6).ToArray();
 if(retry.Length>0){
 if(GameOpen())throw new Exception("Игра открыта. Подбор остановлен.");
 ShowState("Повторный замер","Ещё 50 запросов до смены маршрута");
 var again=await Task.WhenAll(retry.Select(k=>Measure(places[shortlist[k]].host,ct,true,50)));
 ct.ThrowIfCancellationRequested();
 for(int n=0;n<retry.Length;n++)if(again[n]!=null)tested[retry[n]]=again[n];
 }
 }
 var results=tested.Select((r,k)=>new {point=r,index=places[shortlist[k]].index}).Where(x=>x.point!=null)
 .OrderByDescending(x=>GoodDirect(x.point)).ThenBy(x=>x.point.score).ToList();
 chosen=results.Count>0?results[0].index:places[shortlist[0]].index;
 if(mode==Split){
 if(results.Count>0){
 splitBase=results[0].point;
 splitTarget="ping-"+splitBase.region.ToLowerInvariant()+".ds.on.epicgames.com";
 ReadHistory();
 }
 return new string[0];
 }
 if(results.Count>0&&GoodDirect(results[0].point)){
 var best=results[0].point;
 lag=best.ping+" мс";spread=best.jitter+" мс";loss="0%";
 directReady=true;
 pending="Epic · "+best.region+"  ·  50 из 50 ответов  ·  VPN выключен";
 ShowState("Можно играть напрямую","Регион Fortnite · "+Regions[chosen]+"  ·  Выберите его в игре");
 while(true)await Task.Delay(1000,ct);
 }
 if(GameOpen())throw new Exception("Игра открыта. Смена маршрута запрещена.");
 return regions[chosen].Split(' ').Select(c=>"ping-"+c+".ds.on.epicgames.com").ToArray();
 }


 async Task<string[]> Targets(CancellationToken ct){
 if(mode==2)return new[]{custom};
 var regions=Zones;
 var file=Path.Combine(dir,"regions.txt");
 try{
 if(File.Exists(file))regions=ParseRegions(File.ReadAllText(file))??Zones;
 if(File.GetLastWriteTimeUtc(file)<DateTime.UtcNow.AddDays(-1)){
 var data=await Fetch("https://raw.githubusercontent.com/david-daveee/JenJenLink/main/regions.txt",4,ct);
 var valid=ParseRegions(data);
 if(valid!=null){regions=valid;Directory.CreateDirectory(dir);File.WriteAllText(file,data);}
 }
 }catch{}
 ct.ThrowIfCancellationRequested();
 if(mode==Smart||mode==Split)return await BestRegion(regions,ct);
 return regions[mode].Split(' ').Select(c=>"ping-"+c+".ds.on.epicgames.com").ToArray();
 }


 static string Advice(RouteResult plain,RouteResult point){
 if(point==null)return "Нет стабильного ответа · Качество не подтверждено";
 if(plain!=null&&plain.score+15<point.score&&plain.missing<=point.missing)return "Напрямую лучше · VPN остаётся включён";
 if(point.missing>0||point.jitter>40)return "Нестабильная связь · Возможны задержки";
 if(point.ping>160)return "Высокий пинг · Проверьте регион до матча";
 return "Маршрут закреплён · Смена VPN отключена";
 }
 static bool Playable(RouteResult point,RouteResult direct){
 if(point==null||point.missing!=0||point.jitter>40)return false;
 double limit=150;
 if(direct!=null&&direct.missing<=5)
 limit=Math.Min(180,Math.Max(90,direct.ping+40));
 return point.ping<=limit;
 }
 async Task StopForSearch(CancellationToken ct){
 ct.ThrowIfCancellationRequested();
 if(GameOpen()){
 if(Link.Up()){
 ShowState("Подбор остановлен","Игра открыта · Маршрут не подтверждён",true);
 pending="Смена заблокирована до выхода из игры";
 while(Link.Up()&&GameOpen())await Task.Delay(750,ct);
 }
 throw new Exception("Игра запущена. Подбор остановлен.");
 }
 await Link.Stop();
 ct.ThrowIfCancellationRequested();
 if(Link.Up())throw new Exception("Windows не завершила подключение.");
 }
 async Task<bool> StartCandidate(Relay r,string progress,CancellationToken ct){
 ct.ThrowIfCancellationRequested();
 if(GameOpen())throw new Exception("Закройте игру перед сравнением VPN.");
 ShowState("Проверка VPN",progress+"  ·  "+r.provider+"  ·  "+r.Country);
 attempted=true;
 var timer=Stopwatch.StartNew();
 bool ok=await ConnectGame(r,ct);
 ct.ThrowIfCancellationRequested();
 if(udp&&!GameOpen())book.Note(r,ok,0,ok?(int)timer.ElapsedMilliseconds:0);
 if(!ok)await StopForSearch(ct);
 return ok;
 }
 async Task GameWork(CancellationToken ct){
 if(GameOpen())throw new Exception("Закройте игру перед сравнением VPN.");
 chart.Clear();
 var targetsTask=Targets(ct);
 var targets=await targetsTask;
 ReadHistory();
 Relay current=null;
 RouteResult selected=null;
 RouteResult[] before=null;
 int round=0;
 while(selected==null){
 ct.ThrowIfCancellationRequested();
 if(GameOpen())throw new Exception("Закройте игру перед сравнением VPN.");
 round++;answered=0;
 var cached=udp?new List<Relay>():Cached();
 ShowState("Подбор для игры","Проверяем каталог и исходный маршрут");
 var directTask=Task.WhenAll(targets.Select(x=>Measure(x,ct,true)));
 if(udp)await UdpList(ct);else await UpdateList(ct);
 var group=Combine(cached.Where(x=>relays.Any(y=>y.Addr==x.Addr)).ToList(),relays.OrderByDescending(x=>Near(x)).ThenBy(x=>x.extra).ThenByDescending(x=>x.speed)).ToArray();
 if(udp)group=Fair(relays.OrderBy(r=>book.Rate(r)-(Near(r)?40:0))).ToArray();
 if(mode==Smart)group=group.Take(6).ToArray();
 before=await directTask;
 var baseline=before.Where(x=>x!=null).OrderBy(x=>x.score).FirstOrDefault();
 if(baseline!=null)pending="Напрямую · "+baseline.region+" · "+baseline.ping+" мс · Потери "+baseline.missing.ToString("0.#")+"%";
 ct.ThrowIfCancellationRequested();
 var choices=new List<Relay>();
 int checkedCount=0;
 for(int offset=0;offset<group.Length&&selected==null;offset+=12){
 ct.ThrowIfCancellationRequested();
 if(GameOpen())throw new Exception("Закройте игру перед сравнением VPN.");
 var batch=group.Skip(offset).Take(12).ToArray();
 choices.Clear();
 if(udp)choices.AddRange(batch);else{
 var ok=await Task.WhenAll(batch.Select(r=>Quick(r,ct)));
 ct.ThrowIfCancellationRequested();
 choices.AddRange(batch.Where((r,k)=>ok[k]));
 answered+=choices.Count;
 }
 var ordered=choices.OrderBy(r=>book.Rate(r)-(Near(r)?40:0)+(udp?0:RegionalBias(r))).ToList();
 if(udp)ordered=Fair(ordered);
 int width=udp?Math.Max(3,ordered.Select(x=>x.provider).Distinct().Count()):3;
 for(int start=0;start<ordered.Count&&selected==null;start+=width){
 var results=new List<RouteResult>();
 foreach(var r in ordered.Skip(start).Take(width)){
 if(current!=null){await StopForSearch(ct);current=null;}
 checkedCount++;
 if(!await StartCandidate(r,"Попытка "+checkedCount,ct))continue;
 current=r;
 var tests=await Task.WhenAll(targets.Select(x=>Measure(x,ct)));
 ct.ThrowIfCancellationRequested();
 var best=tests.Where((x,k)=>(mode==Smart?Improves(x,before[k]):Playable(x,before[k]))).OrderBy(x=>x.score).FirstOrDefault();
 var observed=best??tests.Where(x=>x!=null).OrderBy(x=>x.score).FirstOrDefault();
 if(observed!=null)Remember(r,observed);
 if(best!=null&&Link.Up()){
 pending=r.provider+" · "+best.region+" · "+best.ping+" мс · Потери 0% · Разброс "+best.jitter+" мс";
 Invalidate();
 best.relay=r;results.Add(best);
 if(!udp&&best.ping<=70&&best.jitter<=15)break;
 }else{
 pending=observed==null?"Нет ответа от игры":("Отклонён · "+observed.ping+" мс · Потери "+observed.missing.ToString("0.#")+"% · Разброс "+observed.jitter+" мс");
 Invalidate();
 await StopForSearch(ct);current=null;
 }
 if(GameOpen())await StopForSearch(ct);
 }
 foreach(var option in results.OrderBy(x=>x.score)){
 if(current!=option.relay){
 if(current!=null){await StopForSearch(ct);current=null;}
 if(!await StartCandidate(option.relay,"Перепроверка",ct))continue;
 current=option.relay;
 }
 int index=Array.FindIndex(targets,x=>mode==2||x.StartsWith("ping-"+option.region.ToLowerInvariant()+"."));
 if(index<0)throw new Exception("Неизвестная игровая площадка.");
 ShowState("Контрольный замер",current.Country+"  ·  "+option.region+"  ·  Не запускайте игру");
 var final=await Measure(targets[index],ct,false,50);
 ct.ThrowIfCancellationRequested();
 if(final!=null)Remember(current,final);
 if((mode==Smart?Improves(final,before[index]):Playable(final,before[index]))&&Link.Up()){
 selected=final;selected.relay=current;break;
 }
 pending="Контрольный замер не прошёл · Поиск продолжается";
 await StopForSearch(ct);current=null;
 }
 if(selected==null&&current!=null){await StopForSearch(ct);current=null;}
 }
 }
 if(selected==null){
 if(mode==Smart)throw new Exception("Нет улучшения. VPN выключен. Попробуйте другой регион.");
 int pause=Math.Min(300,60*Math.Min(5,round));
 pending="Проверено VPN: "+checkedCount+"  ·  Можно отменить поиск";
 for(int left=pause;left>0;left--){
 ct.ThrowIfCancellationRequested();
 if(GameOpen())throw new Exception("Игра запущена. Подбор остановлен.");
 ShowState("Нет подходящих VPN","VPN отключён · Повтор через "+left+" с");
 await Task.Delay(1000,ct);
 }
 pending="";
 }
 }
 ct.ThrowIfCancellationRequested();
 if(current==null||!Link.Up())throw new Exception("VPN оборвался. Повторите подбор до игры.");

 location=current.Country+" · "+current.provider+(mode==Smart?" · "+selected.region:"");
 var target=targets.FirstOrDefault(x=>selected!=null&&x.StartsWith("ping-"+selected.region.ToLowerInvariant()+"."))??targets[0];
 var plain=before.FirstOrDefault(x=>x!=null&&(mode==2||target.StartsWith("ping-"+x.region.ToLowerInvariant()+".")));
 var window=new Queue<List<long>>();
 if(selected!=null){
 lag=selected.ping+" мс";spread=selected.jitter+" мс";loss=selected.missing.ToString("0.#")+"%";
 pending=selected.region+"  ·  До "+(plain==null?"—":plain.ping+" мс")+"  ·  Через VPN "+selected.ping+" мс";
 chart.Add((int)selected.ping);
 }else pending="Нет ответа на ping. Выбор по игре не подтверждён.";
 ShowState("Подключено",Advice(plain,selected),true);
 // Health samples cannot trigger a switch while the game route is pinned.
 while(Link.Up()){
 for(int i=0;i<20&&Link.Up();i++)await Task.Delay(500,ct);
 if(!Link.Up())break;
 var observed=new List<long>();
 var point=await Measure(target,ct,false,6,observed);
 ct.ThrowIfCancellationRequested();
 window.Enqueue(observed);if(window.Count>10)window.Dequeue();
 var total=window.Count*6;
 var received=window.SelectMany(x=>x).ToList();
 var rolling=Grade(received,total);
 chart.Add(point==null?-1:(int)point.ping);
 if(chart.Count>60)chart.RemoveAt(0);
 loss=(100.0*(total-received.Count)/total).ToString("0.#")+"%";
 if(rolling!=null){
 lag=rolling.ping+" мс";spread=rolling.jitter+" мс";
 if(window.Count>=4)Remember(current,rolling);
 }else lag=spread="—";
 detail=Advice(plain,rolling);
 pending="До VPN "+(plain==null?"—":plain.ping+" мс")+"  ·  Получено "+received.Count+" из "+total+" ответов";
 Invalidate();
 }
 throw new Exception("VPN оборвался. Автосмена заблокирована.");
 }


 async Task<bool> ValidateRoute(CancellationToken ct){
 if(mode==Twitch)return await CheckStream(ct);
 if(!RoutedMode)return await Healthy(ct)||await Healthy(ct)||await Healthy(ct);
 using(var budget=CancellationTokenSource.CreateLinkedTokenSource(ct)){
 budget.CancelAfter(8500);
 var apps=CheckApps(budget.Token);
 var timer=Stopwatch.StartNew();
 bool healthy=await Healthy(budget.Token);
 if(!healthy&&!budget.IsCancellationRequested)healthy=await Healthy(budget.Token);
 lag=healthy?timer.ElapsedMilliseconds+" мс":"—";
 try{return await apps&&healthy&&!budget.IsCancellationRequested&&Link.Up();}
 catch(OperationCanceledException){ct.ThrowIfCancellationRequested();return false;}
 }
 }
 async Task Work(CancellationToken ct){
 int errors=0;bool recovering=false,warm=true;
 while(true){
 ct.ThrowIfCancellationRequested();
 answered=0;
 var ready=new List<Relay>();int tried=0;
 using(var lifetime=CancellationTokenSource.CreateLinkedTokenSource(ct)){
 var scan=Discover(ready,warm,lifetime.Token);warm=false;
 try{
 for(int cursor=0;;cursor++){
 while(cursor>=ready.Count&&!scan.IsCompleted)await Task.Delay(40,ct);
 if(scan.IsCompleted)await scan;
 if(cursor>=ready.Count)break;
 var r=ready[cursor];
 ct.ThrowIfCancellationRequested();
 if(RoutedMode&&GameOpen())throw new Exception("Закройте игру до подключения VPN.");
 if(mode==Twitch&&streamTests>=6)throw new Exception("Нет стабильных 15 Мбит/с. Попробуйте позже.");
 ++tried;if(tried>(RoutedMode?12:8))break;
 location=r.Country+" · "+r.provider;lag=udp?"—":Math.Round(r.ms)+" мс";spread=udp||r.old&&r.jitter==0?"—":Math.Round(r.jitter)+" мс";
 usingTcp=r.tcp;r.fastDial=RoutedMode&&udp&&(scanning||cursor+1<ready.Count);
 ShowState(r.tcp?"Подключаем TCP":"Подключаемся",r.Addr+(scanning?"   ·   Поиск резерва":"   ·   В резерве: "+(ready.Count-cursor-1)));
 attempted=true;
 var setup=Stopwatch.StartNew();bool established=false;int code=await Link.Dial(r,ct);
 ct.ThrowIfCancellationRequested();if(code==-2)throw new Exception("Windows не удалось настроить SSTP. Проверьте службу VPN.");
 if(code==0){
 for(int poll=0;poll<25&&!Link.Up();poll++)await Task.Delay(80,ct);
 if(await ValidateRoute(ct)){
 if(udp){
 answered++;
 if(!RoutedMode){
 var timer=Stopwatch.StartNew();
 bool checkedRoute=await Check("https://www.gstatic.com/generate_204","",ct);
 lag=checkedRoute?timer.ElapsedMilliseconds+" мс":"—";}spread=setup.Elapsed.TotalSeconds.ToString("0.0")+" с";
 }
 ct.ThrowIfCancellationRequested();established=true;manual=false;book.Note(r,true,0,(int)setup.ElapsedMilliseconds);var online=Stopwatch.StartNew();if(recovering){swaps++;recovering=false;} errors=0;tried=0;
 ShowState("Подключено",r.host,true);
 if(RoutedMode){streamTests=0;RecordRoute(r,true);pending=mode==Twitch?"Twitch доступен · Скорость при подключении":"При подключении · Epic Games и Discord доступны";Invalidate();}
  try{await MonitorLink(r,ready,cursor,ct);}
 finally{pending="";book.stats[r.Addr].seconds+=Math.Min(7200,(int)online.Elapsed.TotalSeconds);book.Write();}
 ct.ThrowIfCancellationRequested();
 if(GameOpen()){
 autoPinned=true;pending="Игра запущена  ·  Автосмена заблокирована";
 ShowState("Подключено",r.host,true);
 while(Link.Up())await Task.Delay(900,ct);
 throw new Exception("Связь потеряна. Смена VPN заблокирована.");
 }
 recovering=true;
 if(!manual)book.Note(r,false,0,0);
 }
 }
 ct.ThrowIfCancellationRequested();if(!established && code!=633 && code!=756 && code!=720)book.Note(r,false,0,0);
 if(RoutedMode&&GameOpen())await StopForSearch(ct);
 if(!manual)RecordRoute(r,false);
 cooldown[RoutedMode&&udp?r.Addr:r.host]=DateTime.UtcNow.AddMinutes(manual?1:4);
 ShowState("Ищем замену",planned?"Переходим на более быстрый сервер":manual?"Переходим на следующий сервер":code==0&&mode==Twitch?"Проверка Twitch или скорости не пройдена":code==0?"Нет стабильной связи":code==-4?"Сервер не ответил вовремя":code==-3?"Адрес сервера не подтверждён":"Windows: "+code+"  ·  Пробуем следующий сервер");
 manual=false;planned=false;await Link.Stop();for(int poll=0;poll<15&&Link.Up();poll++)await Task.Delay(80,ct);
 if(Link.Up())throw new Exception("Отключите JenJen-Auto в настройках VPN Windows.");
 }
 }finally{lifetime.Cancel();}
 }
 int retry=Math.Min(120,15*(1<<Math.Min(3,errors++)));
 ShowState("Нет соединения","Повтор через "+retry+" с.  ·  Доступно при проверке: "+ready.Count);
 await Task.Delay(retry*1000,ct);
 }}
 async void Toggle(){if(installing)return;
 if(run!=null){run.Cancel();cleaning=true;Invalidate();return;}
 if(RoutedMode&&GameOpen()){ShowState("Игра уже открыта","Закройте игру и подключите VPN до запуска.");return;}
 if(mode==Split&&!File.Exists(UdpGate.Engine)){OfferUdp();return;}
 if(mode==Split)udp=true;
 if(Link.AnyUp()){MessageBox.Show("Отключите оставшееся соединение JenJen-Auto в Windows.");return;}
 streamMean=streamLow="—";streamTests=0;run=new CancellationTokenSource();next=DateTime.MinValue;upgradeUsed=false;planned=false;manual=false;swaps=0;cooldown.Clear();attempted=false;
 string result=mode==Twitch?TwitchHint:RoutedMode?FullHint:Gaming?"Запускайте подбор до входа в игру.":"Выберем сервер с учётом скорости и стабильности";
 pending="";loss="—";answered=0;try{if(mode==Split)await SplitWork(run.Token);else if(Gaming)await GameWork(run.Token);else await Work(run.Token);}
 catch(OperationCanceledException){if(!run.IsCancellationRequested)result="Время ожидания истекло. Повторите позже.";}
 catch(Exception ex){System.Diagnostics.Trace.WriteLine(ex.ToString());result=ex.Message;}
 {
 cleaning=true;Invalidate();
 splitLive=false;usingTcp=false;
 if(mode==Split)try{await SplitRoute.Stop();}catch{result="Проверьте адаптер JenJenSplit.";}
 if(attempted)try{await Link.Cleanup();if(Link.AnyUp())result="Отключите JenJen-Auto в параметрах VPN Windows.";}catch{if(UdpGate.Active)result="Проверьте состояние службы OpenVPN.";else if(!result.Contains("Windows"))result="Проверьте состояние VPN в параметрах Windows.";}
 directReady=false;autoPinned=false;pending="";scanning=false;loss="—";run.Dispose();run=null;cleaning=false;lag=spread="—";location="Автовыбор";
 ShowState(result.StartsWith("Отключите")?"Проверьте VPN":"Отключено",result);
 if(closing)Close();
 }}
 [STAThread] public static void Main(string[] args){
 if(args.Length>0&&args[0]=="--route"){Environment.ExitCode=SplitRoute.Helper(args);return;}
 ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
 using(var mutex=new Mutex(false,"Local\\SakuraLink_6F52")){
 if(!mutex.WaitOne(0))return;
 Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
 var app=new JenJen();
 if(args.Contains("--setup")&&!File.Exists(UdpGate.Engine))app.Shown+=delegate{app.OfferUdp();};
 Application.Run(app);
 }}
}

static class UdpGate {
 public static readonly string Engine=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"OpenVPN\bin\openvpn.exe");
 static string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"OpenVPN");
 static string key;
 static string path;
 public static bool Active {get{return key!=null;}}
 public static bool Up(){
 try{if(SplitRoute.Active)return Active&&client!=null&&!client.HasExited&&Adapter()!=null;
 return Active&&Adapter()!=null&&JenJen.Routed(IPAddress.Parse("1.1.1.1"))&&JenJen.Routed(IPAddress.Parse("149.112.112.112"));}catch{return false;}
 }
 static string Pem(string text,string tag,string type,string anchor="lrzsBiZJdvN0YHeazyjFp8/oo8Cq4RqP/O4FwL3fCMY="){
 var m=Regex.Match(text,"<"+tag+">\\s*-----BEGIN "+type+"-----([A-Za-z0-9+/=\\r\\n]+)-----END "+type+"-----\\s*</"+tag+">");
 if(!m.Success)throw new FormatException();
 var raw=Convert.FromBase64String(m.Groups[1].Value);
 if(tag=="ca")using(var hash=System.Security.Cryptography.SHA256.Create()){
 if(Convert.ToBase64String(hash.ComputeHash(raw))!=anchor)throw new FormatException();
 }
 return "<"+tag+">\n-----BEGIN "+type+"-----\n"+Convert.ToBase64String(raw,Base64FormattingOptions.InsertLineBreaks)+"\n-----END "+type+"-----\n</"+tag+">\n";
 }
 public static List<Relay> Parse(string csv){
 var list=new List<Relay>();
 foreach(string row in csv.Split('\n')){
 try{
 var f=row.Trim().Split(',');
 IPAddress ip;
 if(f.Length!=15||!Regex.IsMatch(f[0],@"\Avpn[0-9]{1,12}\z")||!IPAddress.TryParse(f[1],out ip)||!Relay.Public(ip)||!Regex.IsMatch(f[6],@"\A[A-Z]{2}\z")||Regex.IsMatch(row,"academic|research only",RegexOptions.IgnoreCase))continue;
 var config=Encoding.ASCII.GetString(Convert.FromBase64String(f[14])).Replace("\r","");
 if(!Regex.IsMatch(config,@"(?m)^proto udp\s*$"))continue;
 var ep=Regex.Match(config,@"(?m)^remote ([0-9.]+) ([0-9]{1,5})\s*$");
 if(!ep.Success||ep.Groups[1].Value!=ip.ToString())continue;
 int port=int.Parse(ep.Groups[2].Value);
 if(port<1||port>65535)continue;
 var relay=new Relay{host=f[0]+".opengw.net",port=port,cc=f[6],udpIp=ip.ToString()};
 long speed;long.TryParse(f[4],out speed);relay.speed=speed/1000000.0;
 int.TryParse(f[7],out relay.load);
 relay.profile="client\ndev tun\nproto udp4\nnobind\nremote "+ip+" "+port+
 "\nremote-cert-tls server\nverify-x509-name opengw.net name\ndata-ciphers AES-128-CBC\nauth SHA1\ndisable-dco\nroute-nopull\nredirect-gateway def1\nconnect-retry-max 1\nconnect-timeout 10\nverb 3\n"+
 Pem(config,"ca","CERTIFICATE")+Pem(config,"cert","CERTIFICATE")+Pem(config,"key","RSA PRIVATE KEY");
 list.Add(relay);
 }catch(FormatException){}
 }return list;
 }

 public static string BookPassword(string html){
 var matches=Regex.Matches(html,@"Username:\s*vpnbook\.\s*Password:\s*([A-Za-z0-9]{4,40})\.",RegexOptions.IgnoreCase);
 var values=matches.Cast<Match>().Select(m=>m.Groups[1].Value).Distinct().ToList();
 return values.Count==1?values[0]:"";
 }
 public static List<Relay> BookEntries(string html){
 var found=new List<Relay>();
 foreach(Match m in Regex.Matches(html.Replace("\\\"","\""),@"""hostname"":""([a-z]{2}[0-9]{1,5}\.vpnbook\.com)"",""ipAddress"":""([0-9.]+)"",""countryCode"":""([A-Z]{2})""")){
 IPAddress ip;string h=m.Groups[1].Value;
 if(!IPAddress.TryParse(m.Groups[2].Value,out ip)||!Relay.Public(ip)||found.Any(x=>x.host==h))continue;
 found.Add(new Relay{host=h,port=25000,udpIp=ip.ToString(),cc=m.Groups[3].Value,provider="VPNBook",tcpPort=443,speed=50});
 if(found.Count==24)break;
 }
 return found;
 }
 static string Credentials(string user,string pass){
 if(!Regex.IsMatch(user,@"\A[a-zA-Z0-9._+@-]{1,128}\z")||!Regex.IsMatch(pass,@"\A[^\s<>\x00-\x1f]{4,192}\z"))throw new FormatException();
 return "auth-nocache\n<auth-user-pass>\n"+user+"\n"+pass+"\n</auth-user-pass>\n";
 }
 public static void SetRise(Relay r,string ca,string auth){
 string authData=auth.Replace("\r","");
 string cert=Pem("<cert>"+authData.Substring(authData.IndexOf("-----BEGIN CERTIFICATE-----",StringComparison.Ordinal)).Trim()+"</cert>","cert","CERTIFICATE");
 string privateData=Regex.Match(authData,@"-----BEGIN RSA PRIVATE KEY-----[a-zA-Z0-9+/=\n]+-----END RSA PRIVATE KEY-----").Value;
 r.profile=BaseUdp(r.udpIp,1194)+"auth SHA512\nverify-x509-name "+r.host.Split('.')[0]+" name\ntls-version-min 1.2\nserver-poll-timeout 6\nremote "+r.udpIp+" 80\nremote "+r.udpIp+" 53\n"+
 Pem("<ca>"+ca.Trim()+"</ca>","ca","CERTIFICATE","gl/gaV0BNOe3yA3WJM8zeA2OXn+9eCygyKh+JOEItGg=")+cert+Pem("<key>"+privateData+"</key>","key","RSA PRIVATE KEY");
 }

 static string BaseUdp(string ip,int port){
 return "client\ndev tun\nproto udp4\nnobind\nremote "+ip+" "+port+"\nremote-cert-tls server\ndata-ciphers AES-256-GCM:AES-128-GCM\ndisable-dco\nroute-nopull\nredirect-gateway def1\nconnect-retry-max 1\nconnect-timeout 10\nverb 3\n";
 }
 public static void ConfigureBook(Relay r,string config,string password){
 config=config.Replace("\r","");
 if(!Regex.IsMatch(config,@"(?m)^proto udp[ \t]*$")||!Regex.IsMatch(config,@"(?m)^remote "+Regex.Escape(r.udpIp)+@" 25000[ \t]*$"))throw new FormatException();
 r.profile=BaseUdp(r.udpIp,25000)+"server-poll-timeout 7\nremote "+r.udpIp+" 53\nauth SHA256\n"+Credentials("vpnbook",password)+
 Pem(config,"ca","CERTIFICATE","wMfDZjvSKbzhJ2R97Ohz034CKl0oOjWxYrsSWscLuf8=")+Pem(config,"cert","CERTIFICATE")+Pem(config,"key","PRIVATE KEY");
 }
 public static Relay Proton(string config,string filename,string user,string password){
 config=config.Replace("\r","");
 var cc=Regex.Match(filename,@"^([a-zA-Z]{2})(?:[-._]|[0-9])");
 var proto=Regex.IsMatch(config,@"(?m)^proto[ \t]+udp4?[ \t]*$");
 var remote=Regex.Match(config,@"(?m)^remote[ \t]+([0-9.]+)[ \t]+([0-9]{1,5})(?:[ \t]+udp4?)?[ \t]*$");
 IPAddress ip;
 if(!cc.Success||!proto||!remote.Success||!IPAddress.TryParse(remote.Groups[1].Value,out ip)||!Relay.Public(ip))throw new FormatException();
 var port=int.Parse(remote.Groups[2].Value);
 if(port<1||port>65535)throw new FormatException();
 var block=Regex.Match(config,@"<tls-crypt>\s*-----BEGIN OpenVPN Static key V1-----([a-fA-F0-9\n]+)-----END OpenVPN Static key V1-----\s*</tls-crypt>");
 if(!block.Success||block.Groups[1].Value.Replace("\n","").Length!=512)throw new FormatException();
 var r=new Relay{provider="Proton Free",cc=cc.Groups[1].Value.ToUpperInvariant(),host=ip.ToString(),udpIp=ip.ToString(),port=port,speed=50};
 var spare=Regex.Matches(config,@"(?m)^remote[ \t]+"+Regex.Escape(r.udpIp)+@"[ \t]+([0-9]{1,5})(?:[ \t]+udp4?)?[ \t]*$").Cast<Match>().Select(m=>int.Parse(m.Groups[1].Value)).Where(n=>n!=port&&n>0&&n<=65535).Distinct().Take(2);
 r.profile=BaseUdp(r.udpIp,port)+"server-poll-timeout 6\n"+string.Concat(spare.Select(n=>"remote "+r.udpIp+" "+n+"\n"))+"tun-mtu 1500\nmssfix 1450\nreneg-sec 0\n"+Credentials(user,password)+
 Pem(config,"ca","CERTIFICATE","R0eSyGyg5y9sBOqHy/1JnaOMWPRGbnsljN9n2jRlbjE=")+block.Value+"\n";
 return r;
 }


 // The official interactive service runs the client as the requesting user.
 static System.IO.Pipes.NamedPipeClientStream channel;
 static EventWaitHandle exitSignal;
 static Process client;
 static async Task StartTunnel(string directory,string name){
 var eventName="JenJenExit"+Guid.NewGuid().ToString("N");
 exitSignal=new EventWaitHandle(false,EventResetMode.ManualReset,eventName);
 channel=new System.IO.Pipes.NamedPipeClientStream(".", @"openvpn\service",System.IO.Pipes.PipeDirection.InOut,System.IO.Pipes.PipeOptions.Asynchronous);
 try{await Task.Run(()=>channel.Connect(2500));}
 catch{throw new Exception("Служба OpenVPN Interactive недоступна.");}
 var message=Encoding.Unicode.GetBytes(directory+"\0--config "+name+".ovpn"+" --service "+eventName+" 0\0\0");
 if(message.Length>8192)throw new Exception("Слишком большой профиль.");
 await channel.WriteAsync(message,0,message.Length);
 byte[] reply=new byte[8192];
 var read=channel.ReadAsync(reply,0,reply.Length);
 if(await Task.WhenAny(read,Task.Delay(8000))!=read)throw new Exception("Служба OpenVPN не ответила.");
 string result=Encoding.Unicode.GetString(reply,0,await read);
 var match=Regex.Match(result,@"\A0x00000000\r?\n0x([0-9a-fA-F]{8})\r?\n");
 if(!match.Success)throw new Exception("Служба OpenVPN отклонила подключение.");
 try{client=Process.GetProcessById(Convert.ToInt32(match.Groups[1].Value,16));}
 catch(ArgumentException){client=null;}
 }
 public static async Task<int> Dial(Relay r,CancellationToken ct){
 if(!File.Exists(Engine))throw new Exception("Для UDP нужен OpenVPN Community со службой.");
 if(Active||Adapter()!=null||UdpGate.OtherClient())throw new Exception("Уже есть активный профиль UDP.");
 IPAddress[] ips;try{var lookup=Dns.GetHostAddressesAsync(r.host);if(await Task.WhenAny(lookup,Task.Delay(3500,ct))!=lookup){ct.ThrowIfCancellationRequested();return -3;}ips=await lookup;}catch(SocketException){return -3;}ct.ThrowIfCancellationRequested();
 if(!ips.Any(x=>x.ToString()==r.udpIp))return -3;
 var dir=Path.Combine(root,"config");Directory.CreateDirectory(dir);
 var name="JenJen-"+Guid.NewGuid().ToString("N").Substring(0,12);
 path=Path.Combine(dir,name+".ovpn");
 bool personal=r.provider=="Proton Free"||r.provider=="RiseupVPN";
 if(personal){
 var acl=new System.Security.AccessControl.FileSecurity();
 acl.SetAccessRuleProtection(true,false);
 acl.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(System.Security.Principal.WindowsIdentity.GetCurrent().User,System.Security.AccessControl.FileSystemRights.FullControl,System.Security.AccessControl.AccessControlType.Allow));
 using(var f=new FileStream(path,FileMode.CreateNew,System.Security.AccessControl.FileSystemRights.Write,FileShare.None,4096,FileOptions.None,acl))
 using(var w=new StreamWriter(f,Encoding.ASCII))w.Write(r.profile);
 }else File.WriteAllText(path,r.profile,Encoding.ASCII);
 key=name;
 await StartTunnel(dir,name);
 ct.ThrowIfCancellationRequested();
 if(client==null)return -4;
 var elapsed=Stopwatch.StartNew();
 for(int i=0;i<90&&(!r.fastDial||elapsed.ElapsedMilliseconds<15000);i++){
 await Task.Delay(250,ct);
 if(personal&&i==5)try{File.Delete(path);}catch(IOException){}
 var n=Adapter();
 if(n!=null){Link.Name=n.Name;if(Up()){if(personal)File.Delete(path);return 0;}}
 if(client.HasExited)return -4;
 }
 return -4;
 }
 public static bool OtherClient(){foreach(var p in Process.GetProcessesByName("openvpn"))using(p){try{if(!p.HasExited)return true;}catch{return true;}}return false;} public static NetworkInterface Adapter(){
 return NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n=>n.OperationalStatus==OperationalStatus.Up&&
 (n.Description.IndexOf("TAP-Windows",StringComparison.OrdinalIgnoreCase)>=0||n.Description.StartsWith("OpenVPN"))&&n.GetIPProperties().UnicastAddresses.Any(x=>x.Address.AddressFamily==AddressFamily.InterNetwork&&x.Address.GetAddressBytes()[0]!=169));
 }
 public static async Task<int> Stop(){
 if(!Active)return 0;
 if(exitSignal!=null)exitSignal.Set();
 try{if(path!=null)File.Delete(path);}catch{}
 for(int i=0;i<50;i++){
 await Task.Delay(250);
 if((client==null||client.HasExited)&&Adapter()==null){
 if(client!=null){client.Dispose();client=null;}
 if(channel!=null){channel.Dispose();channel=null;}
 if(exitSignal!=null){exitSignal.Dispose();exitSignal=null;}
 try{if(path!=null)File.Delete(path);}catch{}
 key=null;Link.Name=Link.Primary;return 0;
 }}
 throw new Exception("OpenVPN ещё не завершил сеанс.");
 }
}

static class SplitRoute {
 const string Pattern=@"{""log"":{""level"":""error"",""timestamp"":false},""inbounds"":[{""type"":""tun"",""interface_name"":""JenJenSplit"",""address"":[""172.29.253.1/30"",""fdca:96ab:21::1/126""],""auto_route"":true,""dns_mode"":""disabled"",""route_address"":[""0.0.0.0/2"",""64.0.0.0/2"",""128.0.0.0/2"",""192.0.0.0/2"",""2000::/3""],""mtu"":1380,""stack"":""mixed""}],""outbounds"":[{""type"":""direct"",""tag"":""physical"",""bind_interface"":""@LAN@""},{""type"":""direct"",""tag"":""vpn"",""bind_interface"":""@VPN@""}],""route"":{""rules"":[{""process_name"":[""FortniteClient-Win64-Shipping.exe"",""FortniteClient-Win64-Shipping_EAC_EOS.exe"",""FortniteClient-Win64-Shipping_BE.exe"",""FortniteLauncher.exe""],""action"":""route"",""outbound"":""physical""},{""ip_version"":6,""action"":""reject""}],""final"":""vpn""}}";
 const string Hash="221A7ECB4E3CAA723F77976ED4E085D625F54D776D1425492AEEF4A90CB814D6";

 const string ZipDigest="8CCCFC8E6C8F1FE5C52095F62140B86C0B507A94B94010DB4281B7DEC7C27405";
 const string Bundle="sing-box-1.14.11-windows-amd64";
 public static string FileName {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SakuraLink",Bundle,"sing-box.exe");}}
 public static async Task Ensure(CancellationToken ct){
 if(File.Exists(FileName))using(var current=File.OpenRead(FileName)){if(Digest(current)==Hash)return;}
 string dir=Path.GetDirectoryName(FileName);
 Directory.CreateDirectory(dir);
 var tmp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".tmp");
 try{
 using(var http=new HttpClient{Timeout=TimeSpan.FromSeconds(100),MaxResponseContentBufferSize=80000000}){
 using(var response=await http.GetAsync("https://github.com/SagerNet/sing-box/releases/download/v1.14.11/"+Bundle+".zip",ct)){
 response.EnsureSuccessStatusCode();
 using(var data=new MemoryStream(await response.Content.ReadAsByteArrayAsync())){
 if(Digest(data)!=ZipDigest)throw new IOException();
 data.Position=0;
 using(var zip=new System.IO.Compression.ZipArchive(data,System.IO.Compression.ZipArchiveMode.Read)){
 using(var src=zip.GetEntry(Bundle+"/sing-box.exe").Open())
 using(var dest=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write))await src.CopyToAsync(dest,81920,ct);
 }
 }
 }}
 using(var src=File.OpenRead(tmp))if(Digest(src)!=Hash)throw new IOException();
 if(File.Exists(FileName))File.Replace(tmp,FileName,null);else File.Move(tmp,FileName);
 }catch(OperationCanceledException){throw;}
 catch{throw new Exception("Не удалось скачать или проверить sing-box с GitHub.");}
 finally{try{File.Delete(tmp);}catch{}}
 }
 // Windows x64 JOBOBJECT_EXTENDED_LIMIT_INFORMATION, BasicLimitInformation.LimitFlags.
 [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit,Size=144)]
 struct Limits{[System.Runtime.InteropServices.FieldOffset(16)] public uint Flags;}
 [System.Runtime.InteropServices.DllImport("kernel32.dll",EntryPoint="CreateJobObjectW")]
 static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateJobObject(IntPtr attrs,IntPtr name);
 [System.Runtime.InteropServices.DllImport("kernel32.dll")]
 static extern bool SetInformationJobObject(Microsoft.Win32.SafeHandles.SafeFileHandle job,int kind,ref Limits limits,int size);
 [System.Runtime.InteropServices.DllImport("kernel32.dll")]
 static extern bool AssignProcessToJobObject(Microsoft.Win32.SafeHandles.SafeFileHandle job,IntPtr process);

 public static string Digest(Stream stream){
 using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
 }
 static string Escape(string s){
 if(s.Any(c=>char.IsControl(c)))throw new Exception();
 return s.Replace("\\","\\\\").Replace("\"","\\\"");
 }
 static string Interface(int i){
 return NetworkInterface.GetAllNetworkInterfaces().First(n=>n.OperationalStatus==OperationalStatus.Up&&n.Supports(NetworkInterfaceComponent.IPv4)&&n.GetIPProperties().GetIPv4Properties().Index==i).Name;
 }
 public static bool Routed(){
 return NetworkInterface.GetAllNetworkInterfaces().Any(n=>n.Name=="JenJenSplit"&&n.OperationalStatus==OperationalStatus.Up);
 }
 static string Event(string id){return @"Local\JenJenSplit"+id;}
 public static int Helper(string[] a){
 try{
 if(a.Length!=5||a[0]!="--route")return 2;
 var id=Guid.ParseExact(a[2],"N").ToString("N");
 using(var parent=Process.GetProcessById(int.Parse(a[1])))
 using(var stop=EventWaitHandle.OpenExisting(Event(id))){
 if(!string.Equals(parent.MainModule.FileName,Process.GetCurrentProcess().MainModule.FileName,StringComparison.OrdinalIgnoreCase))return 3;
 var lan=Interface(int.Parse(a[3]));var vpn=Interface(int.Parse(a[4]));
 if(lan==vpn||Routed()||UdpGate.Adapter()==null||UdpGate.Adapter().Name!=vpn)return 4;
 var config=Pattern.Replace("@LAN@",Escape(lan)).Replace("@VPN@",Escape(vpn));
 using(var file=File.Open(FileName,FileMode.Open,FileAccess.Read,FileShare.Read)){
 if(Digest(file)!=Hash)return 5;
 using(var job=CreateJobObject(IntPtr.Zero,IntPtr.Zero))
 using(var p=new Process()){
 var limits=new Limits{Flags=0x2000};
 if(job.IsInvalid||!SetInformationJobObject(job,9,ref limits,144))return 8;
 p.StartInfo=new ProcessStartInfo(FileName,"run -c stdin"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardError=true,RedirectStandardOutput=true,WorkingDirectory=Environment.SystemDirectory};
 p.ErrorDataReceived+=delegate(object sender,DataReceivedEventArgs e){};
 p.Start();try{
 if(!AssignProcessToJobObject(job,p.Handle))return 9;
 p.BeginErrorReadLine();p.BeginOutputReadLine();
 var b=Encoding.UTF8.GetBytes(config);
 p.StandardInput.BaseStream.Write(b,0,b.Length);p.StandardInput.Close();
 while(!parent.HasExited&&!stop.WaitOne(200)){
 if(p.HasExited)return 6;
 }
 }finally{if(!p.HasExited){p.Kill();p.WaitForExit(4000);}}
 }
 }
 }
 return 0;
 }catch{return 7;}
 }
 static EventWaitHandle stopSignal;
 static Process worker;
 public static bool Active {get{return worker!=null&&!worker.HasExited&&Routed();}}
 public static async Task Start(int lan,int vpn,CancellationToken ct){
 if(worker!=null||Routed())throw new Exception("Уже есть разделённый маршрут.");
 string id=Guid.NewGuid().ToString("N");
 stopSignal=new EventWaitHandle(false,EventResetMode.ManualReset,Event(id));
 var self=Process.GetCurrentProcess();
 var psi=new ProcessStartInfo(self.MainModule.FileName,"--route "+self.Id+" "+id+" "+lan+" "+vpn){UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=Environment.SystemDirectory};
 try{worker=await Task.Run(()=>Process.Start(psi));}catch{throw new Exception("Windows не разрешила разделение маршрутов.");}
 for(int i=0;i<80;i++){
 ct.ThrowIfCancellationRequested();
 if(worker.HasExited)throw new Exception("Не удалось включить TUN · код "+worker.ExitCode);
 if(Routed()){await Task.Delay(1100,ct);if(Active)return;}
 await Task.Delay(200,ct);
 }
 throw new Exception("Маршрут не готов");
 }
 public static async Task Stop(){
 if(stopSignal!=null)stopSignal.Set();
 if(worker!=null){
 await Task.Run(()=>worker.WaitForExit(6500));
 worker.Dispose();worker=null;
 }
 if(stopSignal!=null){stopSignal.Dispose();stopSignal=null;}
 }
}

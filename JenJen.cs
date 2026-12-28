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
[assembly: System.Reflection.AssemblyVersion("0.5.0.0")]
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

class Relay { public bool extra; public bool old,validated,quickStart;
 public string host,cc; public int port,load; public double speed,ms,jitter,rank;
 public string Addr {get{return host+(port==443?"":":"+port);}}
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
 var handshake=tls.AuthenticateAsClientAsync(host);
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
 public static bool AnyUp(){try{return NetworkInterface.GetAllNetworkInterfaces().Any(n=>profiles.Contains(n.Name)&&n.OperationalStatus==OperationalStatus.Up);}catch(NetworkInformationException){return true;}}
 static readonly string sys=Environment.SystemDirectory;
 static string ps=Path.Combine(sys,@"WindowsPowerShell\v1.0\powershell.exe");
 static string ras=Path.Combine(sys,"rasdial.exe");
  public static bool Up(){
 try{return NetworkInterface.GetAllNetworkInterfaces().Any(n=>n.Name==Name&&n.NetworkInterfaceType==NetworkInterfaceType.Ppp&&n.OperationalStatus==OperationalStatus.Up);}
 catch(NetworkInformationException){return false;}
 }
 static Task<int> Run(string exe,string args,int timeout,CancellationToken ct){
 return Task.Run(()=>{
 ct.ThrowIfCancellationRequested();
 using(var p=new Process{StartInfo=new ProcessStartInfo(exe,args){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=sys}}){
 p.Start();
 var sw=Stopwatch.StartNew();
 while(!p.WaitForExit(150)){if(exe==ras && timeout>9000){if((ct.IsCancellationRequested||sw.ElapsedMilliseconds>timeout) && sw.ElapsedMilliseconds%1200<160)Stop().Wait(1200);continue;}if(ct.IsCancellationRequested||sw.ElapsedMilliseconds>timeout){try{p.Kill();}catch{}ct.ThrowIfCancellationRequested();return -1;}}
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
 public static void Prepare(Relay next,CancellationToken ct){
 prepared=next==null?null:next.Addr;
 standby="JenJen-Reserve-"+session+"-"+(++sequence);
 staging=next==null?null:Configure(standby,next,ct);
 }
 public static async Task<int> Dial(Relay r,CancellationToken ct){
 bool staged=staging!=null && await staging==0 && prepared==r.Addr;
 staging=null;prepared=null;
 if(staged)Name=standby;
 else if(await Configure(Name,r,ct)!=0)return -2;
  // RAS can report a busy port while Windows finishes disconnecting the old route.
 int dialCode=await Run(ras,Name+" vpn vpn",45000,ct);
 if(dialCode==633 || dialCode==756){
 await Task.Delay(450,ct);
 dialCode=await Run(ras,Name+" vpn vpn",45000,ct);
 }
 return dialCode;
 }
 public static Task<int> Stop(){return Run(ras,Name+" /disconnect",9000,CancellationToken.None);}
 public static async Task Cleanup(){
  if(staging!=null)try{await staging;}catch{}
 staging=null;prepared=null;
 await Stop();
 foreach(string Name in profiles.ToArray()){for(int retry=0;retry<3;retry++){if(0==
 await PS("if(Get-VpnConnection -Name '"+Name+"' -ErrorAction SilentlyContinue){Remove-VpnConnection -Name '"+Name+"' -Force}",CancellationToken.None)){profiles.Remove(Name);break;}await Task.Delay(500);}}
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
 try{var saved=File.ReadAllLines(Path.Combine(dir,"mode.txt"));int selected;if(int.TryParse(saved[0],out selected)&&selected>0&&selected<Regions.Length&&selected!=2)mode=selected;else if(saved[0]=="2"&&ValidHost(saved[1])){mode=2;custom=saved[1];}
 if(Gaming)detail="До трёх VPN со сменой IP. Дождитесь окончания подбора.";}catch{}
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
 if(e.Button==MouseButtons.Left&&e.Y<180&&!exit.Contains(e.Location)&&!mini.Contains(e.Location)){moving=true;drag=e.Location;Capture=true;}
 };
 MouseUp+=delegate{moving=false;Capture=false;};
 MouseCaptureChanged+=delegate{if(!Capture)moving=false;};
 MouseLeave+=delegate{hover=0;Invalidate();};
 MouseMove+=delegate(object sender,MouseEventArgs e){
 if(moving){Left+=e.X-drag.X;Top+=e.Y-drag.Y;return;}
 int h=run==null&&modeButton.Contains(e.Location)?5:live&&!Gaming&&!autoPinned&&swap.Contains(e.Location)?4:action.Contains(e.Location)?1:mini.Contains(e.Location)?2:exit.Contains(e.Location)?3:0;
 if(h!=hover){hover=h;Invalidate();}
 Cursor=h>0?Cursors.Hand:Cursors.Default;
 };
 MouseClick+=delegate(object sender,MouseEventArgs e){
 if(e.Button!=MouseButtons.Left)return;
 if(run==null&&modeButton.Contains(e.Location)){PickMode();return;}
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
 string button=cleaning?"Отключение…":run==null?"Подключиться":live?"Отключиться":"Отменить";
 var cx=action.X+action.Width/2;
 if(run==null)using(var p=new Pen(BackColor,2.2f)){g.DrawArc(p,cx-88,328,17,17,-60,300);g.DrawLine(p,cx-79,325,cx-79,335);}
 Txt(g,button,18,BackColor,action.X+(run==null?13:0),323,action.Width,true,true);
 if(live&&!Gaming&&!autoPinned){Box(g,285,309,202,54,32,hover==4?Hex("513751"):Hex("362940"));Txt(g,"Сменить сервер",16,pink,285,325,202,true,true);}
 Box(g,26,390,468,153,36,Hex("272137"));
 using(var p=new Pen(Hex("41374E"))){g.DrawLine(p,46,444,474,444);g.DrawLine(p,182,464,182,523);g.DrawLine(p,339,464,339,523);}
 using(var b=new SolidBrush(live?mint:run==null?muted:pink))g.FillEllipse(b,48,413,9,9);
 Txt(g,cleaning?"Завершение":live?"VPN подключён":run==null?"VPN отключён":"Автоподбор",15,Color.White,66,406,212,true);
 Txt(g,"VPN Gate    /    SSTP",14,muted,341,407,149,true);
 string[] names={"Отклик","Разброс","Смены"},vals={lag,spread,swaps.ToString()};
 if(Gaming){names=new[]{"Пинг игры","Разброс","Потери"};vals=new[]{lag,spread,loss};}
 for(int i=0;i<3;i++){
 int x=26+i*156;Txt(g,vals[i],22,Color.White,x,459,156,true,true);Txt(g,names[i],14,muted,x,495,156,false,true);}
 Txt(g,relays.Count==0?"Каталог серверов":"В каталоге: "+relays.Count+"    ·    Ответили: "+answered,16,Color.White,33,562,323,true);
 Txt(g,Gaming?"Игра":scanning?"Проверка…":"↻  15 мин",14,pink,377,563,110,true,true);
 Txt(g,pending.Length>0?pending:relays.Count==0?pool:"Стран: "+relays.Select(r=>r.cc).Distinct().Count()+"   ·   Европа: "+relays.Count(Europe)+"   ·   "+pool,14,muted,33,590,459);
 Txt(g,"Публичные серверы могут вести журналы. При обрыве",13,muted,33,631,460);
 Txt(g,"возможны прямой трафик и потеря игровой сессии.",13,muted,33,651,460);
 }

 static async Task<string> Fetch(string url,int seconds,CancellationToken ct){
 using(var h=new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false,AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate})
 using(var client=new HttpClient(h){Timeout=TimeSpan.FromSeconds(seconds),MaxResponseContentBufferSize=url.StartsWith("https://raw.githubusercontent.com/")?16000000:5000000}){
 client.DefaultRequestHeaders.UserAgent.ParseAdd("JenJenLink/0.5.0");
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
 var pages=new List<string>("gb fr nl de pl fi se ch it es cz at ro no ie be".Split(' '));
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
 }catch(HttpRequestException){if(++failures>=5&&item.Length>2)break;}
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
 pending=pin?"Игра запущена  ·  Автосмена заблокирована":"";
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
 if(!scanning&&r.quickStart&&!upgradeUsed&&target==null&&queue.Count>cursor+1){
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
 if(!scanning&&DateTime.UtcNow>=next&&(refresh==null||refresh.IsCompleted)){refresh=UpdateList(lifetime.Token);if(expansion.IsCompleted)expansion=Expand(lifetime.Token);}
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
 async Task Discover(List<Relay> queue,bool warm,CancellationToken ct){
 scanning=true;
 try{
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

 static readonly string[] Regions={"Обычный VPN","Европа","Другая игра","США · Восток","США · Центр","США · Запад","Бразилия","Азия","Океания","Ближний Восток"};
 static readonly string[] Zones={"","de fr gb","","va oh","tx ia mx","ncal or","sao","tok","syd","bah mum il"};
 bool autoPinned;
 int mode;
 bool Gaming {get{return mode!=0;}}
 string custom="",loss="—";
 Rectangle modeButton=new Rectangle(60,279,400,28);
 string ModeName {get{return mode==0?"Обычный VPN":mode!=2?"Fortnite  ·  "+Regions[mode]:"Игра  ·  "+custom;}}
 void PickMode(){
 var menu=new ContextMenuStrip{BackColor=Hex("30283F"),ForeColor=Color.White,ShowImageMargin=false};
 menu.Items.Add("Обычный VPN",null,delegate{SetMode(0);});
 for(int k=1;k<Regions.Length;k++){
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
 mode=m;
 try{Directory.CreateDirectory(dir);File.WriteAllLines(Path.Combine(dir,"mode.txt"),new[]{mode.ToString(),custom});}catch{}
 ShowState("Готово к подключению",Gaming?"До трёх VPN со сменой IP. Дождитесь окончания подбора.":"Выберем сервер с учётом скорости и стабильности");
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
 static bool Routed(IPAddress ip){
 uint index;
 return GetBestInterface(BitConverter.ToUInt32(ip.GetAddressBytes(),0),out index)==0&&NetworkInterface.GetAllNetworkInterfaces().Any(n=>n.Name==Link.Name&&n.OperationalStatus==OperationalStatus.Up&&n.GetIPProperties().GetIPv4Properties().Index==index);
 }
 class RouteResult{
 public Relay relay;
 public double ping,jitter,missing,score;
 public string region;
 }
 static RouteResult Grade(List<long> samples,int total){
 if(samples.Count<total/2+1)return null;
 samples.Sort();
 double med=samples[samples.Count/2],j=samples.Last()-samples.First(),lost=100.0*(total-samples.Count)/total;
 return new RouteResult{ping=med,jitter=j,missing=lost,score=med+j*.65+lost*4};
 }
 async Task<RouteResult> Measure(string host,CancellationToken ct){
 try{
 var dns=Dns.GetHostAddressesAsync(host);
 if(await Task.WhenAny(dns,Task.Delay(2500,ct))!=dns)return null;
 var ip=(await dns).FirstOrDefault(Relay.Public);
 if(ip==null)return null;
 var samples=new List<long>();
 using(var p=new Ping()){
 for(int i=0;i<8;i++){
 ct.ThrowIfCancellationRequested();
 if(!Routed(ip))return null;
 try{var reply=await p.SendPingAsync(ip,850);if(reply.Status==IPStatus.Success&&ip.Equals(reply.Address))samples.Add(reply.RoundtripTime);}catch(PingException){}
 await Task.Delay(140,ct);
 }}
 if(!Routed(ip))return null;
 var result=Grade(samples,8);
 if(result!=null)result.region=mode!=2?host.Split('.')[0].Substring(5).ToUpperInvariant():"Игра";
 return result;
 }catch(OperationCanceledException){throw;}catch{return null;}
 }
 bool Near(Relay r){
 switch(mode){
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
 if(code==633||code==756)throw new Exception("Порт VPN занят Windows. Повторите позже.");if(code!=0)return false;
 for(int i=0;i<25&&!Link.Up();i++)await Task.Delay(100,ct);
 return await Healthy(ct)||await Healthy(ct);
 }
 async Task GameWork(CancellationToken ct){
 if(GameOpen())throw new Exception("Закройте игру перед сравнением VPN.");
 var cached=Cached();
 ShowState("Подбор для игры","Проверяем кандидатов до запуска игры");
 await UpdateList(ct);
 var group=Combine(cached.Where(x=>relays.Any(y=>y.Addr==x.Addr)).ToList(),relays.OrderByDescending(x=>Near(x)).ThenBy(x=>x.extra).ThenByDescending(x=>x.speed)).Take(24).ToArray();
 var choices=new List<Relay>();
 for(int i=0;i<group.Length;i+=12){
 var batch=group.Skip(i).Take(12).ToArray();
 var ok=await Task.WhenAll(batch.Select(r=>Quick(r,ct)));
 ct.ThrowIfCancellationRequested();
 choices.AddRange(batch.Where((r,k)=>ok[k]));
 answered=choices.Count;
 if(choices.Count>=3)break;
 }
 var shortlist=choices.OrderBy(r=>book.Rate(r)-(Near(r)?40:0)).GroupBy(r=>r.host).Select(g=>g.First()).Take(3).ToList();
 var results=new List<RouteResult>();
 var targets=mode==2?new[]{custom}:Zones[mode].Split(' ').Select(c=>"ping-"+c+".ds.on.epicgames.com").ToArray();
 Relay current=null;
 for(int i=0;i<shortlist.Count;i++){
 ct.ThrowIfCancellationRequested();
 if(GameOpen())break;
 if(current!=null){
 await Link.Stop();await Task.Delay(2200,ct);
 if(Link.Up())break;
 current=null;
 }
 if(GameOpen())break;
 var r=shortlist[i];
 ShowState("Сравниваем VPN",(i+1)+" из "+shortlist.Count+"  ·  "+r.Country+"  ·  Не запускайте игру");
 attempted=true;
 if(!await ConnectGame(r,ct)){
 if(GameOpen()&&Link.Up()){current=r;break;}
 await Link.Stop();await Task.Delay(1800,ct);
 if(Link.Up())throw new Exception("Windows не завершила подключение.");
 continue;
 }
 current=r;
 var tests=await Task.WhenAll(targets.Select(x=>Measure(x,ct)));
 ct.ThrowIfCancellationRequested();
 var best=tests.Where(x=>x!=null).OrderBy(x=>x.score).FirstOrDefault();
 if(best!=null&&Link.Up()){best.relay=r;results.Add(best);}
 if(GameOpen())break;
 }
 var winner=results.OrderBy(x=>x.score).FirstOrDefault();
 if(winner!=null&&winner.relay!=current&&!GameOpen()){
 if(current!=null){await Link.Stop();await Task.Delay(2200,ct);}
 if(!Link.Up()){
 current=null;
 foreach(var option in results.OrderBy(x=>x.score)){
 ct.ThrowIfCancellationRequested();
 if(GameOpen())break;
 ShowState("Выбираем маршрут",option.relay.Country+"  ·  Проверяем подключение");
 if(await ConnectGame(option.relay,ct)){
 current=option.relay;
 var final=await Task.WhenAll(targets.Select(x=>Measure(x,ct)));
 var measured=final.Where(x=>x!=null).OrderBy(x=>x.score).FirstOrDefault();
 if(measured!=null){option.region=measured.region;option.ping=measured.ping;option.jitter=measured.jitter;option.missing=measured.missing;}
 else option.region="до переподключения";
 break;}
 if(GameOpen()&&Link.Up()){current=option.relay;break;}
 await Link.Stop();await Task.Delay(1800,ct);if(Link.Up())break;
 }
 }
 }
 ct.ThrowIfCancellationRequested();
 if(current==null||!Link.Up())throw new Exception("Нет готового VPN. Повторите подбор до игры.");
 var selected=results.Find(x=>x.relay==current);
 location=current.Country;
 if(selected!=null){
 lag=selected.ping+" мс";spread=selected.jitter+" мс";loss=selected.missing.ToString("0.#")+"%";
 pending="Замер через VPN  ·  "+selected.region+"  ·  Маршрутов: "+results.Count;
 }else pending="Нет ответа на ping. Выбор по игре не подтверждён.";
 ShowState("Подключено","Маршрут закреплён  ·  Можно запускать игру",true);
 // No failover, health-driven disconnect or manual swap in this session.
 while(Link.Up())await Task.Delay(900,ct);
 throw new Exception("VPN оборвался. Автосмена заблокирована.");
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
 ++tried;if(tried>8)break;
 location=r.Country;lag=Math.Round(r.ms)+" мс";spread=r.old&&r.jitter==0?"—":Math.Round(r.jitter)+" мс";
 ShowState("Подключаемся",r.Addr+(scanning?"   ·   Поиск резерва":"   ·   В резерве: "+(ready.Count-cursor-1)));
 attempted=true;
 var setup=Stopwatch.StartNew();bool established=false;int code=await Link.Dial(r,ct);
 ct.ThrowIfCancellationRequested();if(code==-2)throw new Exception("Windows не удалось настроить SSTP. Проверьте службу VPN.");
 if(code==0){
 for(int poll=0;poll<25&&!Link.Up();poll++)await Task.Delay(80,ct);
 if(await Healthy(ct)||await Healthy(ct)||await Healthy(ct)){
 ct.ThrowIfCancellationRequested();established=true;manual=false;book.Note(r,true,0,(int)setup.ElapsedMilliseconds);var online=Stopwatch.StartNew();if(recovering){swaps++;recovering=false;} errors=0;tried=0;
 ShowState("Подключено",r.host,true);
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
 cooldown[r.host]=DateTime.UtcNow.AddMinutes(manual?1:4);
 ShowState("Ищем замену",planned?"Переходим на более быстрый сервер":manual?"Переходим на следующий сервер":code==0?"Нет стабильной связи":"Windows: "+code+"  ·  Пробуем следующий сервер");
 manual=false;planned=false;if(code!=0||Link.Up()){await Link.Stop();await Task.Delay(code==756?2000:250,ct);}for(int poll=0;poll<15&&Link.Up();poll++)await Task.Delay(80,ct);
 if(Link.Up())throw new Exception("Отключите JenJen-Auto в настройках VPN Windows.");
 }
 }finally{lifetime.Cancel();}
 }
 int retry=Math.Min(120,15*(1<<Math.Min(3,errors++)));
 ShowState("Нет соединения","Повтор через "+retry+" с.  ·  Доступно при проверке: "+ready.Count);
 await Task.Delay(retry*1000,ct);
 }}
 async void Toggle(){
 if(run!=null){run.Cancel();cleaning=true;Invalidate();return;}
 if(Link.AnyUp()){MessageBox.Show("Отключите оставшееся соединение JenJen-Auto в Windows.");return;}
 run=new CancellationTokenSource();next=DateTime.MinValue;upgradeUsed=false;planned=false;manual=false;swaps=0;cooldown.Clear();attempted=false;
 string result=Gaming?"Запускайте подбор до входа в игру.":"Выберем сервер с учётом скорости и стабильности";
 pending="";loss="—";answered=0;try{if(Gaming)await GameWork(run.Token);else await Work(run.Token);}
 catch(OperationCanceledException){}
 catch(Exception ex){System.Diagnostics.Trace.WriteLine(ex.ToString());result=ex.Message;}
 {
 cleaning=true;Invalidate();
 if(attempted)try{await Link.Cleanup();if(Link.AnyUp())result="Отключите JenJen-Auto в параметрах VPN Windows.";}catch{result="Проверьте состояние VPN в параметрах Windows.";}
 autoPinned=false;pending="";scanning=false;loss="—";run.Dispose();run=null;cleaning=false;lag=spread="—";location="Автовыбор";
 ShowState(result.StartsWith("Отключите")?"Проверьте VPN":"Отключено",result);
 if(closing)Close();
 }}
 [STAThread] public static void Main(string[] args){
 ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
 using(var mutex=new Mutex(false,"Local\\SakuraLink_6F52")){
 if(!mutex.WaitOne(0))return;
 Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
 Application.Run(new JenJen());
 }}
}

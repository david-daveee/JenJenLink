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

class Relay {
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
 all.Add(r);if(all.Count>=300)break;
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
 return tls.IsAuthenticated;
 }}}
 catch{return false;}
 }
 public async Task<bool> Probe(CancellationToken ct){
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
 await Task.Delay(90,ct);
 }
 if(times.Count<2)return false;Score(times);return true;
 }catch(OperationCanceledException){throw;}catch{return false;}
 }
}
class Link {
  static readonly string session=Guid.NewGuid().ToString("N").Substring(0,8);
 static int sequence;static HashSet<string> profiles=new HashSet<string>();static string standby;
 public static readonly string Primary="Sakura-Auto-"+session;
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
 standby="Sakura-Reserve-"+session+"-"+(++sequence);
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
class Stability {
 int fails;
 public bool Failed(bool healthy){if(healthy)fails=0;else fails++;return fails>=3;}
}
class Sakura:Form {
 static readonly Color pink=Color.FromArgb(255,170,204), muted=Color.FromArgb(193,183,208), mint=Color.FromArgb(119,229,202);
 string title="Готово к запуску",detail="Автоподбор по качеству связи с этого ПК",pool="Список загрузится при подключении",note="Серверы добровольцев могут вести журналы подключений.";
 string state="ОФЛАЙН",location="Автовыбор",lag="—",spread="—";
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
 path.AddArc(0,0,36,36,180,90);path.AddArc(484,0,36,36,270,90);path.AddArc(484,604,36,36,0,90);path.AddArc(0,604,36,36,90,90);path.CloseFigure();
 Region=new Region(path);
 }}
 NotifyIcon tray=new NotifyIcon();
 public Sakura(){
 Text="Sakura Link";ClientSize=new Size(520,640);FormBorderStyle=FormBorderStyle.None;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;
 BackColor=Color.FromArgb(23,19,36);DoubleBuffered=true;
 Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);tray.Icon=Icon;tray.Text=Text;
 tray.Click+=delegate{Show();WindowState=FormWindowState.Normal;Activate();tray.Visible=false;};
 Resize+=delegate{if(WindowState==FormWindowState.Minimized){tray.Visible=true;Hide();}};
 FormClosed+=delegate{tray.Dispose();};
 FormClosing+=delegate(object sender,FormClosingEventArgs e){if(run!=null){closing=true;e.Cancel=true;run.Cancel();}};
  MouseDown+=delegate(object sender,MouseEventArgs e){
 if(e.Button==MouseButtons.Left&&e.Y<180&&!exit.Contains(e.Location)&&!mini.Contains(e.Location)){moving=true;drag=e.Location;Capture=true;}
 };
 MouseUp+=delegate{moving=false;Capture=false;};
 MouseCaptureChanged+=delegate{if(!Capture)moving=false;};
 MouseLeave+=delegate{hover=0;Invalidate();};
 MouseMove+=delegate(object sender,MouseEventArgs e){
 if(moving){Left+=e.X-drag.X;Top+=e.Y-drag.Y;return;}
 int h=action.Contains(e.Location)?1:mini.Contains(e.Location)?2:exit.Contains(e.Location)?3:0;
 if(h!=hover){hover=h;Invalidate();}
 Cursor=h>0?Cursors.Hand:Cursors.Default;
 };
 MouseClick+=delegate(object sender,MouseEventArgs e){
 if(e.Button!=MouseButtons.Left)return;
 if(exit.Contains(e.Location))Close();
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
 protected override void OnPaint(PaintEventArgs e){
 var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
 using(var bg=new LinearGradientBrush(new Rectangle(0,0,520,215),Color.FromArgb(39,30,61),Color.FromArgb(166,96,144),90f))g.FillRectangle(bg,0,0,520,215);
 var rand=new Random(216);
 for(int i=0;i<70;i++)g.FillEllipse(Brushes.LavenderBlush,rand.Next(520),rand.Next(156),1,1);
 for(int i=7;i>0;i--)using(var halo=new SolidBrush(Color.FromArgb(10,255,185,185)))g.FillEllipse(halo,220-i*8,55-i*8,80+i*16,80+i*16);
 using(var moon=new SolidBrush(live?mint:Color.FromArgb(255,218,214)))g.FillEllipse(moon,222,57,76,76);
 for(int j=0;j<3;j++){
 var pts=new List<Point>{new Point(0,216)};
 for(int i=0;i<=520;i+=4)pts.Add(new Point(i,(int)(135+j*23+18*Math.Sin(i*.018+j*2)+6*Math.Sin(i*.047)+rand.Next(4))));
 pts.Add(new Point(520,216));using(var b=new SolidBrush(new[]{Color.FromArgb(107,75,126),Color.FromArgb(62,47,88),BackColor}[j]))g.FillPolygon(b,pts.ToArray());
 }
 using(var branch=new Pen(BackColor,5)){
 g.DrawBezier(branch,530,62,465,105,428,56,342,118);branch.Width=2;g.DrawBezier(branch,465,79,421,77,403,45,380,52);
 }
 for(int i=0;i<63;i++){int x=rand.Next(350,522);float y=80+(x-440)*(x-440)*.004f-(x-440)*.18f;if(i%3==0){x=rand.Next(374,445);y=52+(x-380)*.35f;}Flower(g,x,y+rand.Next(-14,14),rand.Next(3,10)/12f,i%3==0?pink:Color.FromArgb(237,139+rand.Next(80),187));}
 g.DrawIcon(Icon,new Rectangle(19,12,31,31));
 Txt(g,"Sakura Link",18,Color.White,57,14,180,true);
 if(hover>=2)Box(g,hover==2?424:468,8,40,36,18,Color.FromArgb(48,255,190,210));
 using(var pen=new Pen(Color.WhiteSmoke,1.6f)){
 g.DrawLine(pen,438,27,450,27);g.DrawLine(pen,483,21,493,31);g.DrawLine(pen,493,21,483,31);}
 Box(g,195,169,130,28,28,Color.FromArgb(47,39,65));
 Txt(g,state,11,live?mint:pink,195,175,130,true,true);
 Txt(g,title,28,Color.White,8,207,504,true,true);Txt(g,detail,14,muted,12,251,496,false,true);
 var accent=live?mint:pink;
 for(int i=4;i>0;i--)Box(g,92-i*3,297-i*2,336+i*6,56+i*5,56+i*4,Color.FromArgb(6,accent));
 Box(g,92,297,336,56,55,hover==1?ControlPaint.Light(accent):accent);
 Txt(g,cleaning?"Отключение…":run==null?"Подключиться":live?"Отключиться":"Отменить",18,BackColor,92,312,336,true,true);
 Box(g,24,382,472,98,32,Color.FromArgb(40,33,56));
 string[] names={"Сервер","Отклик","Разброс","Смены"},vals={location,lag,spread,swaps.ToString()};int[] pos={43,213,315,414,493};
 for(int i=0;i<4;i++){
 Txt(g,names[i],13,muted,pos[i],401,pos[i+1]-pos[i]);Txt(g,vals[i],16,Color.White,pos[i],429,pos[i+1]-pos[i],true);}
 Txt(g,"VPN GATE     /     SSTP",12,pink,31,502,240,true);Txt(g,"АВТО  ·  15 МИН",12,muted,375,502,140,true);
 Txt(g,pool,15,Color.White,31,526,465);
 Txt(g,"Отклик измеряется до VPN перед подключением.",13,muted,31,551,470);
 Txt(g,note,12,muted,31,588,470);Txt(g,"При обрыве возможны прямой трафик и потеря матча.",12,muted,31,607,470);
 }
 static async Task<string> Fetch(string url,int seconds,CancellationToken ct){
 using(var h=new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false})
 using(var client=new HttpClient(h){Timeout=TimeSpan.FromSeconds(seconds),MaxResponseContentBufferSize=5000000}){
 client.DefaultRequestHeaders.UserAgent.ParseAdd("SakuraLink/0.2");
 using(var result=await client.GetAsync(url,ct)){result.EnsureSuccessStatusCode();return await result.Content.ReadAsStringAsync();}
 }}
 async Task UpdateList(CancellationToken ct){
 if(DateTime.UtcNow<next&&relays.Count>0)return;
 string path=Path.Combine(dir,"pool.html");bool cached=false;
 List<Relay> fresh=new List<Relay>();
 try{
 string html=await Fetch("https://www.vpngate.net/en/",12,ct);
 fresh=Relay.Parse(html);
 if(fresh.Count>0){try{Directory.CreateDirectory(dir);File.WriteAllText(path,html);}catch{}}
 }catch{}
 ct.ThrowIfCancellationRequested();
 if(fresh.Count==0){
 cached=true;
 try{if(File.Exists(path)&&File.GetLastWriteTimeUtc(path)>DateTime.UtcNow.AddHours(-24))fresh=Relay.Parse(File.ReadAllText(path));}catch{}
 }
 if(fresh.Count>0){
 try{Relay.RefreshCsv(fresh,await Fetch("https://www.vpngate.net/api/iphone/",9,ct));}catch{}
 ct.ThrowIfCancellationRequested();relays=fresh;
 }
 next=DateTime.UtcNow.AddMinutes(cached?2:15);
 pool=relays.Count==0?"Каталог недоступен":String.Format("{0} серверов  ·  {1} стран  ·  {2}",relays.Count,relays.Select(r=>r.cc).Distinct().Count(),cached?"резервная копия":DateTime.Now.ToString("HH:mm"));
 Invalidate();
 }
 void ShowState(string t,string d,bool connected=false){
 title=t;detail=d;live=connected;state=connected?"ПОДКЛЮЧЕНО":run==null?"ОФЛАЙН":"АВТОПОДБОР";Invalidate();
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
 async Task MonitorLink(Relay r,CancellationToken ct){
 var guard=new Stability();var elapsed=Stopwatch.StartNew();
 long nextCheck=6500;int missing=0;
 Task<bool> check=null;Task refresh=null;
 using(var lifetime=CancellationTokenSource.CreateLinkedTokenSource(ct)){
 try{
 for(;;){
 await Task.Delay(125,ct);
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
 if(DateTime.UtcNow>=next&&(refresh==null||refresh.IsCompleted))refresh=UpdateList(lifetime.Token);
 }
 }finally{lifetime.Cancel();}
 }}
 async Task Work(CancellationToken ct){
 int errors=0;bool recovering=false;
 while(true){
 ct.ThrowIfCancellationRequested();
 ShowState("Обновляем список","Загружаем публичные адреса VPN Gate");
 await UpdateList(ct);
 var candidates=relays.Where(r=>!cooldown.ContainsKey(r.host)||cooldown[r.host]<DateTime.UtcNow).GroupBy(r=>r.cc).SelectMany(group=>group.OrderByDescending(r=>r.speed/(1+r.load*.1)).Select((r,i)=>new{r,i})).OrderBy(x=>x.i).Select(x=>x.r).ToList();
 var ready=new List<Relay>();
 for(int i=0;i<candidates.Count;i+=8){
 ct.ThrowIfCancellationRequested();
 ShowState("Измеряем отклик",Math.Min(i+8,candidates.Count)+" из "+candidates.Count+"   ·   Три замера с этого компьютера");
 var batch=candidates.Skip(i).Take(8).ToArray();
 var ok=await Task.WhenAll(batch.Select(r=>r.Probe(ct)));
 for(int j=0;j<ok.Length;j++)if(ok[j])ready.Add(batch[j]);
 }
 int tried=0;
  ready=ready.OrderBy(r=>r.rank).ToList();
 ShowState("Проверяем резерв","Проверка сертификатов и времени отклика");
 var shortlist=ready.Take(8).ToArray();
 var valid=await Task.WhenAll(shortlist.Select(r=>r.CheckTls(ct)));
 ct.ThrowIfCancellationRequested();
 ready=shortlist.Where((r,i)=>valid[i]).OrderBy(r=>r.rank).Concat(ready.Skip(8)).ToList();
 for(int cursor=0;cursor<ready.Count;cursor++){var r=ready[cursor];
 ct.ThrowIfCancellationRequested();
 ++tried;if(tried>8)break;
 location=r.Country;lag=Math.Round(r.ms)+" мс";spread=Math.Round(r.jitter)+" мс";
 ShowState("Подключаемся",r.Addr+"   ·   В резерве: "+(ready.Count-cursor-1));
 attempted=true;
 int code=await Link.Dial(r,ct);
 ct.ThrowIfCancellationRequested();if(code==-2)throw new Exception("Windows не удалось настроить SSTP. Проверьте службу VPN.");
 if(code==0){
 for(int poll=0;poll<25&&!Link.Up();poll++)await Task.Delay(80,ct);
 if(await Healthy(ct)||await Healthy(ct)||await Healthy(ct)){
 if(recovering){swaps++;recovering=false;} errors=0;tried=0;
 Link.Prepare(ready.Skip(cursor+1).FirstOrDefault(),ct);ShowState("Подключено",r.host,true);
 await MonitorLink(r,ct);ct.ThrowIfCancellationRequested();recovering=true;
 }
 }
 cooldown[r.host]=DateTime.UtcNow.AddMinutes(4);
 ShowState("Ищем замену",code==0?"Нет стабильной связи":"Windows: "+code+"  ·  Пробуем следующий сервер");
 if(code!=0||Link.Up()){await Link.Stop();await Task.Delay(code==756?2000:250,ct);}for(int poll=0;poll<15&&Link.Up();poll++)await Task.Delay(80,ct);
 if(Link.Up())throw new Exception("Отключите Sakura-Auto в настройках VPN Windows.");
 }
 int retry=Math.Min(120,15*(1<<Math.Min(3,errors++)));
 ShowState("Нет соединения","Повтор через "+retry+" с.  ·  Доступно при проверке: "+ready.Count);
 await Task.Delay(retry*1000,ct);
 }}
 async void Toggle(){
 if(run!=null){run.Cancel();cleaning=true;Invalidate();return;}
 if(Link.AnyUp()){MessageBox.Show("Отключите оставшееся соединение Sakura-Auto в Windows.");return;}
 run=new CancellationTokenSource();next=DateTime.MinValue;swaps=0;cooldown.Clear();attempted=false;
 string result="Автоподбор по качеству связи с этого ПК";
 try{await Work(run.Token);}
 catch(OperationCanceledException){}
 catch(Exception ex){System.Diagnostics.Trace.WriteLine(ex.ToString());result=ex.Message;}
 {
 cleaning=true;Invalidate();
 if(attempted)try{await Link.Cleanup();if(Link.AnyUp())result="Отключите Sakura-Auto в параметрах VPN Windows.";}catch{result="Проверьте состояние VPN в параметрах Windows.";}
 run.Dispose();run=null;cleaning=false;lag=spread="—";location="Автовыбор";
 ShowState(result.StartsWith("Отключите")?"Проверьте VPN":"Отключено",result);
 if(closing)Close();
 }}
 [STAThread] public static void Main(string[] args){
 ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
 using(var mutex=new Mutex(false,"Local\\SakuraLink_6F52")){
 if(!mutex.WaitOne(0))return;
 Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
 Application.Run(new Sakura());
 }}
}











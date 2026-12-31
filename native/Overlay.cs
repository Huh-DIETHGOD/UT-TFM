using System;
using System.Linq;
using System.IO;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using F=System.Windows.Forms;
using System.Reflection;
#pragma warning disable 0649
public class Spot {public double x,y,z; public string k,t;public int rank;}
public class Layer {public int n; public string id;public object[][] regions;}
public class Map {public string name,svg;public int rotation;public double[][] bounds;public Spot[] points;public Layer[] floors;
 public double W{get{return rotation==180?bounds[0][0]-bounds[1][0]:bounds[1][1]-bounds[0][1];}}
 public double H{get{return rotation==180?bounds[1][1]-bounds[0][1]:bounds[0][0]-bounds[1][0];}}
 public Point XY(Spot p){
 if(rotation==90)return new Point(bounds[1][1]-p.z,bounds[0][0]-p.x);
 if(rotation==270)return new Point(p.z-bounds[0][1],p.x-bounds[1][0]);
 return new Point(bounds[0][0]-p.x,p.z-bounds[0][1]);}
}
public class Options {public int map=0,w=420,h=310;public double opacity=1,zoom=3,left=40,top=60;public bool color=false,round=true,follow=true,names=true,exits=true,auto=true;}
class Overlay:Window{
 static string Read(string n){using(var r=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(n)))return r.ReadToEnd();}
 static JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=10000000};
 static string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"UT-TFM.json");
 static Map[] maps;
 Options o=new Options();Map m;int floor=1;
 DrawingGroup scene;Point center,player;bool located;double yaw,scale;
 string folder="",last="";F.NotifyIcon tray;DispatcherTimer timer=new DispatcherTimer();
 Dictionary<string,XElement> ids;
 Brush B(string s){if(s=="none")return null;try{var c=(Color)ColorConverter.ConvertFromString(s);if(c.G==255&&c.B==255&&c.R==0)return Brushes.Cyan;if(o.color)return new SolidColorBrush(c);byte g=(byte)((c.R*3+c.G*6+c.B)/10);return new SolidColorBrush(Color.FromArgb(c.A,g,g,g));}catch{return Brushes.Gray;}}
 static double D(string s){return double.Parse(s,CultureInfo.InvariantCulture);}
 static string attr(XElement e,string name){return (string)e.Attribute(name)??"";}
 static Dictionary<string,string> colors=new Dictionary<string,string>{
 {"land","#405749"},{"trees","#293f34"},{"building","#202827"},{"floor","#919488"},{"locked","#c18b47"},{"stairs","#ffbe59"},{"cement","#69706e"},{"rock","#888878"},{"water","#397797"},{"wood","#705843"},{"tarmac","#666c66"},{"gravel","#807560"},{"danger","#88e17761"}};
 static Dictionary<string,string> lines=new Dictionary<string,string>{{"fence","#bbbfac"},{"road_tarmac","#98988b"},{"road_gravel","#8d795b"},{"railroad","#202626"},{"powerline","#b9aa75"},{"map_border","#809387"}};
 void Draw(XElement e,DrawingContext dc,string fill,string stroke,double weight){
 var tag=e.Name.LocalName;
 foreach(var c in attr(e,"class").Split(' ')){
 if(colors.ContainsKey(c)){fill=colors[c];stroke=c=="building"?"#adadad":"none";weight=.65;}
 if(lines.ContainsKey(c)){stroke=lines[c];fill="none";weight=c=="railroad"?3:1;}
 if(c=="road_small")weight=5;if(c=="road_medium")weight=8;if(c=="road_large")weight=12;}
 foreach(var spec in (attr(e,"style")+";fill:"+attr(e,"fill")+";stroke:"+attr(e,"stroke")).Split(';')){
 var a=spec.Split(':');if(a.Length!=2||a[1]=="")continue;
 if(a[0]=="fill")fill=a[1];if(a[0]=="stroke")stroke=a[1];if(a[0]=="stroke-width")double.TryParse(a[1],out weight);}
 int count=0;
 foreach(Match t in Regex.Matches(attr(e,"transform"),@"(translate|scale)\(([^)]+)\)")){
 var v=Regex.Split(t.Groups[2].Value.Trim(),@"[,\s]+").Select(D).ToArray();
 if(t.Groups[1].Value=="scale")dc.PushTransform(new ScaleTransform(v[0],v.Length>1?v[1]:v[0]));
 else dc.PushTransform(new TranslateTransform(v[0],v.Length>1?v[1]:0));count++;}
 if(tag=="g"){foreach(var child in e.Elements())Draw(child,dc,fill,stroke,weight);}
 if(tag=="use"){var a=e.Attributes().FirstOrDefault(x=>x.Name.LocalName=="href");if(a!=null&&ids.ContainsKey(a.Value))Draw(ids[a.Value],dc,fill,stroke,weight);}
 if(tag=="circle"||tag=="path"){
 Geometry geo;
 if(tag=="circle")geo=new EllipseGeometry(new Point(D(attr(e,"cx")),D(attr(e,"cy"))),D(attr(e,"r")),D(attr(e,"r")));
 else geo=Geometry.Parse("F1 "+attr(e,"d"));
 dc.DrawGeometry(B(fill),stroke=="none"?null:new Pen(B(stroke),weight),geo);}
 while(count-->0)dc.Pop();
 }
 void Build(){
 var svg=XElement.Parse(m.svg);ids=new Dictionary<string,XElement>();
 foreach(var e in svg.Descendants())if(attr(e,"id")!="")ids["#"+attr(e,"id")]=e;
 var box=attr(svg,"viewBox").Split(' ').Select(D).ToArray();
 scene=new DrawingGroup();
 using(var dc=scene.Open()){
 dc.PushTransform(new ScaleTransform(m.W/box[2],m.H/box[3]));
 var target=m.floors.First(f=>f.n==floor).id;
 var ground=m.floors.First(f=>f.n==1).id;
 foreach(var e in svg.Elements().Where(e=>e.Name.LocalName=="g").OrderBy(e=>attr(e,"id")==target?1:0)){
 bool on=attr(e,"id")==target||attr(e,"data-keep-with-group")==target;
 if(!on&&(attr(e,"id")!=ground||m.rotation!=180))continue;
 dc.PushOpacity(on?1:.36);Draw(e,dc,"#262626","none",1);dc.Pop();}
 dc.Pop();}
 scene.Freeze();RefreshMaps();
 }
 protected override void OnRender(DrawingContext d){
 base.OnRender(d);if(scene==null)return;
 Paint(d,ActualWidth,ActualHeight);} void Paint(DrawingContext d,double w,double h,bool main=false){
 var mid=new Point(w/2,h/2);
 Geometry mask=!main&&o.round?(Geometry)new EllipseGeometry(mid,w/2,h/2):new RectangleGeometry(new Rect(0,0,w,h));
 d.PushClip(mask);
 d.DrawGeometry(Brushes.Transparent,null,mask);
 double scale=Math.Min(w/m.W,h/m.H)*(main?mainZoom:(located||!o.follow?o.zoom:1));
 Point center=main?mainCenter:this.center;if(main)mainScale=scale;else this.scale=scale;
 Vector delta=new Vector(mid.X-center.X*scale,mid.Y-center.Y*scale);
 d.PushTransform(new MatrixTransform(scale,0,0,scale,delta.X,delta.Y));d.DrawDrawing(scene);d.Pop();
 var taken=new List<Rect>();
 foreach(var p in m.points){
 var uv=m.XY(p);Point q=new Point(uv.X*scale,uv.Y*scale)+delta;
 if(o.exits&&p.k=="pmc"){d.DrawEllipse(Brushes.Cyan,new Pen(Brushes.Black,1.5),q,4,4);}
 if(o.names&&p.k=="label"&&p.rank<16){
 var label=new FormattedText(p.t,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Microsoft YaHei UI"),13,Brushes.White,1.0);
 var r=new Rect(q.X-label.Width/2-3,q.Y-10,label.Width+6,20);
 if(taken.Any(a=>a.IntersectsWith(r)))continue;taken.Add(r);
 d.DrawRoundedRectangle(B("#aa101010"),null,r,3,3);d.DrawText(label,new Point(r.X+3,r.Y+1));}}
 if(located){
 var q=new Point(player.X*scale,player.Y*scale)+delta;
 d.PushTransform(new TranslateTransform(q.X,q.Y));d.PushTransform(new RotateTransform(yaw));
 d.DrawGeometry(B("#7700ffff"),null,Geometry.Parse("M0 0L-23 -44H23Z"));
 d.DrawGeometry(Brushes.Cyan,new Pen(Brushes.White,1.6),Geometry.Parse("M0 -12L-8 8L0 5L8 8Z"));d.Pop();d.Pop();}
 d.Pop();}

 static double Num(object v){return Convert.ToDouble(v);}
 static bool Between(double v,object a,object b){return v>=Math.Min(Num(a),Num(b))&&v<=Math.Max(Num(a),Num(b));}
 int GetFloor(Spot p){
 int best=1;double score=double.MinValue;
 foreach(var f in m.floors)foreach(var r in f.regions??new object[0][]){
 if(p.y<Num(r[0])||p.y>=Num(r[1]))continue;
 var boxes=r[2] as object[];
 if(boxes!=null&&!boxes.Any(b=>{var pair=(object[])b;var a=(object[])pair[0];var c=(object[])pair[1];return Between(p.x,a[0],c[0])&&Between(p.z,a[1],c[1]);}))continue;
 double s=Num(r[0])+(boxes==null?0:1000000);if(s>score){best=f.n;score=s;}}
 return best;}
 bool Locate(string name){
 var match=Regex.Match(name,@"_([+\-0-9., eE]+)_([+\-0-9., eE]+)(?:_|\.png)");
 if(!match.Success)return false;
 try{
 var v=match.Groups[1].Value.Split(',').Select(D).ToArray();var r=match.Groups[2].Value.Split(',').Select(D).ToArray();
 if(v.Length!=3||r.Length!=4)return false;
 var p=new Spot{x=v[0],y=v[1],z=v[2]};var uv=m.XY(p);
 if(uv.X< -20||uv.X>m.W+20||uv.Y< -20||uv.Y>m.H+20)return false;
 yaw=Math.Atan2(2*(r[0]*r[2]+r[1]*r[3]),1-2*(r[0]*r[0]+r[1]*r[1]))*180/Math.PI-m.rotation;
 located=true;player=uv;if(o.follow)center=uv;
 var n=GetFloor(p);if(o.auto&&n!=floor){floor=n;Build();}
 RefreshMaps();return true;
 }catch(FormatException){return false;}}
 void Scan(){
 if(folder=="")return;
 try{var f=new DirectoryInfo(folder).EnumerateFiles("*.png").OrderByDescending(x=>x.LastWriteTimeUtc).FirstOrDefault();
 if(f==null||last==f.Name)return;last=f.Name;
 if(!Locate(f.Name))tray.ShowBalloonTip(2500,"UT-TFM","无法定位，请确认地图及截图文件名。",F.ToolTipIcon.Info);
 }catch(IOException){folder="";}catch(UnauthorizedAccessException){folder="";}finally{if(folder=="")RefreshMaps();}}
 void SelectMap(int i){o.map=i;m=maps[i];mainZoom=1;mainCenter=center=new Point(m.W/2,m.H/2);floor=1;located=false;Build();}
 void Resize(){Width=o.w;Height=o.round?o.w:o.h;Opacity=o.opacity;RefreshMaps();}
 void Save(){o.left=Left;o.top=Top;try{File.WriteAllText(file,json.Serialize(o));}catch(IOException){}}
 MenuItem Item(ItemsControl parent,string text,Action a,bool selected=false){
 var b=new MenuItem{Header=text,IsChecked=selected};b.Background=B("#141414");b.Foreground=selected?Brushes.Cyan:Brushes.White;b.MouseEnter+=(s,e)=>{b.Foreground=Brushes.Black;b.Background=Brushes.Cyan;};b.MouseLeave+=(s,e)=>{b.Foreground=selected?Brushes.Cyan:Brushes.White;b.Background=B("#141414");};parent.Items.Add(b);
 if(a!=null)b.Click+=(s,e)=>{a();if(!ending){Resize();Save();}e.Handled=true;};return b;}
 void Connect(){using(var dlg=new F.FolderBrowserDialog()){
 dlg.Description="选择 Escape from Tarkov 下的 Screenshots 文件夹";
 dlg.SelectedPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Escape from Tarkov","Screenshots");
 if(dlg.ShowDialog()==F.DialogResult.OK){folder=dlg.SelectedPath;last="";Scan();}}}
 void Menu(){
 var menu=new ContextMenu{Background=B("#111111"),Foreground=Brushes.White,BorderBrush=Brushes.Cyan,BorderThickness=new Thickness(1)};
 Item(menu,"UT-TFM    "+m.name+"   "+(folder==""?"未连接":"监听中"),null).IsEnabled=false;
 Item(menu,"连接游戏截图目录…",Connect);
 if(folder!="")Item(menu,"断开并清除位置",()=>{folder="";SelectMap(o.map);});
 var sel=Item(menu,"切换地图",null);
 for(int i=0;i<maps.Length;i++){int j=i;Item(sel,maps[i].name,()=>SelectMap(j),i==o.map);}
 var fl=Item(menu,"楼层",null);Item(fl,"自动切层",()=>o.auto=true,o.auto);
 foreach(var f in m.floors)Item(fl,f.n<0?"B1":f.n+"F",()=>{o.auto=false;floor=f.n;Build();},!o.auto&&floor==f.n);
 menu.Items.Add(new Separator());
 Item(menu,"圆形地图",()=>o.round=true,o.round);Item(menu,"矩形地图",()=>o.round=false,!o.round);
 var size=Item(menu,o.round?"直径":"宽度",null);
 foreach(int v in new[]{200,260,320,360,420,500,600,760})Item(size,v+" px",()=>o.w=v,v==o.w);
 if(!o.round){var height=Item(menu,"高度",null);foreach(int v in new[]{160,200,240,310,360,420,500,600})Item(height,v+" px",()=>o.h=v,v==o.h);}
 var op=Item(menu,"地图不透明度",null);foreach(int v in new[]{25,40,55,70,85,100})Item(op,v+"%",()=>o.opacity=v/100.0,v==Math.Round(o.opacity*100));
 var zoom=Item(menu,"缩放",null);foreach(int v in new[]{1,2,3,4,6,8,12})Item(zoom,v+"×",()=>{o.zoom=v;if(!located)o.follow=false;},v==o.zoom);
 Item(menu,"跟随位置",()=>{o.follow=!o.follow;if(o.follow&&located)center=player;},o.follow);
 Item(menu,"彩色地图",()=>{o.color=!o.color;Build();},o.color);
 Item(menu,"显示地名",()=>o.names=!o.names,o.names);
 Item(menu,"PMC 撤离点",()=>o.exits=!o.exits,o.exits);
 Item(menu,"复位全图",()=>{o.follow=false;o.zoom=1;center=new Point(m.W/2,m.H/2);});
 Item(menu,"操作说明与地图许可",()=>{var win=new Window{Title="UT-TFM",Width=580,Height=460,Topmost=true,Content=new TextBox{Text="左键拖动浮窗，滚轮缩放，Shift + 拖动平移地图。右键设置。选择地图后连接截图目录，每次游戏截图更新定位。仅供参考。青色点表示 PMC 撤离区域。\\n\\n".Replace("\\n","\n")+Read("license.txt"),TextWrapping=TextWrapping.Wrap,IsReadOnly=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(15)}};win.Show();});
 Item(menu,IsVisible?"关闭置顶浮窗":"开启置顶浮窗",Toggle);Item(menu,"返回主地图",Restore);Item(menu,"退出程序",()=>host.Close());
 menu.Placement=System.Windows.Controls.Primitives.PlacementMode.MousePoint;menu.IsOpen=true;}
 Window host;
 MainView canvas;
 Button toggleButton,connectButton,colorButton;
 TextBlock status;
 ComboBox picker;
 bool ending;
 double mainZoom=1,mainScale=1;
 Point mainCenter;
 sealed class MainView:FrameworkElement{
  public Overlay owner;
  protected override void OnRender(DrawingContext dc){
   dc.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));
   if(ActualWidth>0&&ActualHeight>0)owner.Paint(dc,ActualWidth,ActualHeight,true);
  }
 }
 void RefreshMaps(){
  InvalidateVisual();
  if(canvas==null)return;
  canvas.InvalidateVisual();
  picker.SelectedIndex=o.map;
  toggleButton.Content=IsVisible?"关闭置顶浮窗":"开启置顶浮窗";
  toggleButton.Background=IsVisible?Brushes.Cyan:B("#252525");
  toggleButton.Foreground=IsVisible?Brushes.Black:Brushes.Cyan;
  colorButton.Content=o.color?"切换水墨":"切换彩色";
  connectButton.Content=folder==""?"连接截图目录":"断开连接";
  status.Text=m.name+"   /   "+(floor<0?"B1":floor+"F")+"     ·     "+(folder==""?"未连接":located?"已定位":"等待截图")+"     ·     滚轮缩放，拖动平移，P 键切换置顶浮窗";
 }
 void Toggle(){
  if(IsVisible)Hide();else Show();
  RefreshMaps();
 }
 void Restore(){host.WindowState=WindowState.Normal;host.Activate();}
 Button Tool(Panel bar,string title,Action action){
  var btn=new Button{Content=title,Padding=new Thickness(13,7,13,7),Margin=new Thickness(4),Background=B("#252525"),Foreground=Brushes.White,BorderBrush=B("#505050"),FontSize=14};
  btn.Click+=(sender,e)=>{action();RefreshMaps();Save();};bar.Children.Add(btn);return btn;
 }
 void CreateHost(){
  var layout=new DockPanel();
  host=new Window{Title="UT-TFM · 塔科夫地图",Width=1100,Height=740,MinWidth=660,MinHeight=440,Background=B("#101010"),Content=layout,WindowStartupLocation=WindowStartupLocation.CenterScreen};
  var bar=new WrapPanel{Margin=new Thickness(12)};
  DockPanel.SetDock(bar,Dock.Top);layout.Children.Add(bar);
  bar.Children.Add(new TextBlock{Text="UT-TFM",FontSize=22,FontWeight=FontWeights.Bold,Foreground=Brushes.Cyan,Margin=new Thickness(8,5,18,5)});
  picker=new ComboBox{ItemsSource=maps.Select(x=>x.name).ToArray(),SelectedIndex=o.map,Width=126,Margin=new Thickness(4),FontSize=14,VerticalContentAlignment=VerticalAlignment.Center};
  picker.SelectionChanged+=(s,e)=>{if(picker.SelectedIndex>=0&&picker.SelectedIndex!=o.map){SelectMap(picker.SelectedIndex);Save();}};
  bar.Children.Add(picker);
  connectButton=Tool(bar,"连接截图目录",()=>{if(folder=="")Connect();else{folder="";SelectMap(o.map);}});
  toggleButton=Tool(bar,"开启置顶浮窗",Toggle);
  colorButton=Tool(bar,"切换彩色",()=>{o.color=!o.color;Build();});
  Tool(bar,"全图",()=>{mainZoom=1;mainCenter=new Point(m.W/2,m.H/2);});
  Tool(bar,"我的位置",()=>{if(located){mainCenter=player;mainZoom=Math.Max(2,mainZoom);}else MessageBox.Show(host,"请先连接截图目录，在当前地图使用游戏内截图键。","UT-TFM");});
  Tool(bar,"设置",Menu);
  status=new TextBlock{Foreground=Brushes.LightGray,Margin=new Thickness(20,10,20,12)};
  DockPanel.SetDock(status,Dock.Bottom);layout.Children.Add(status);
  canvas=new MainView{owner=this,Margin=new Thickness(12),ClipToBounds=true,Cursor=Cursors.Hand};layout.Children.Add(canvas);
  Point initial=new Point(),basePoint=new Point();
  canvas.MouseLeftButtonDown+=(s,e)=>{initial=e.GetPosition(canvas);basePoint=mainCenter;canvas.CaptureMouse();};
  canvas.MouseLeftButtonUp+=(s,e)=>canvas.ReleaseMouseCapture();
  canvas.MouseMove+=(s,e)=>{if(canvas.IsMouseCaptured&&mainScale>0){var p=basePoint-(e.GetPosition(canvas)-initial)/mainScale;mainCenter=new Point(Math.Max(0,Math.Min(m.W,p.X)),Math.Max(0,Math.Min(m.H,p.Y)));canvas.InvalidateVisual();}};
  canvas.MouseWheel+=(s,e)=>{double old=mainZoom;mainZoom=Math.Min(16,Math.Max(1,old*Math.Pow(1.25,Math.Sign(e.Delta))));var v=e.GetPosition(canvas)-new Point(canvas.ActualWidth/2,canvas.ActualHeight/2);mainCenter+=v*((1-old/mainZoom)/mainScale);if(mainZoom==1)mainCenter=new Point(m.W/2,m.H/2);canvas.InvalidateVisual();};
  canvas.MouseRightButtonUp+=(s,e)=>Menu();
  host.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.P&&!e.IsRepeat){Toggle();e.Handled=true;}};
  host.Closed+=(s,e)=>{ending=true;timer.Stop();if(tray!=null){tray.Dispose();Save();}if(IsVisible)Hide();};
  RefreshMaps();
 }
 Overlay(bool test){
 WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;ResizeMode=ResizeMode.NoResize;Topmost=true;Title="UT-TFM";
 if(test)return;
 try{o=json.Deserialize<Options>(File.ReadAllText(file))??new Options();}catch{}
 Left=Math.Max(0,Math.Min(SystemParameters.WorkArea.Width-100,o.left));Top=Math.Max(0,Math.Min(SystemParameters.WorkArea.Height-100,o.top));
 Resize();SelectMap(o.map);
 tray=new F.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),Text="UT-TFM · 右键设置",Visible=true};
 tray.MouseClick+=(s,e)=>{if(e.Button==F.MouseButtons.Left)Restore();else Menu();};
 ShowInTaskbar=false;ShowActivated=false;Closing+=(s,e)=>{if(!ending){e.Cancel=true;Hide();RefreshMaps();}};
 MouseRightButtonUp+=(s,e)=>Menu();
 Point start=new Point(),origin=new Point();
 MouseLeftButtonDown+=(s,e)=>{if(Keyboard.Modifiers!=ModifierKeys.Shift){DragMove();Save();return;}start=e.GetPosition(this);origin=center;CaptureMouse();};
 MouseMove+=(s,e)=>{if(IsMouseCaptured&&scale>0&&e.LeftButton==MouseButtonState.Pressed){o.follow=false;var p=origin-(e.GetPosition(this)-start)/scale;center=new Point(Math.Max(0,Math.Min(m.W,p.X)),Math.Max(0,Math.Min(m.H,p.Y)));RefreshMaps();}};
 MouseLeftButtonUp+=(s,e)=>{ReleaseMouseCapture();Save();};
 MouseWheel+=(s,e)=>{if(!located&&o.follow){o.follow=false;o.zoom=1;}o.zoom=Math.Max(1,Math.Min(16,o.zoom+Math.Sign(e.Delta)*.5));RefreshMaps();Save();};
 timer.Interval=TimeSpan.FromSeconds(1);timer.Tick+=(s,e)=>Scan();timer.Start();
 CreateHost();
 }
 [STAThread]public static void Main(string[] args){
 CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
 maps=json.Deserialize<Map[]>(Read("maps.json"));
 if(args.Length>0&&args[0]=="--test"){
 var win=new Overlay(true);int n=0;
 foreach(bool color in new[]{false,true})for(int i=0;i<maps.Length;i++){win.o.color=color;win.SelectMap(i);foreach(var f in win.m.floors){win.floor=f.n;win.Build();if(win.scene.Bounds.IsEmpty)throw new Exception("empty");n++;}foreach(var p in win.m.points)win.GetFloor(p);}
 win.SelectMap(0);if(!win.Locate("test_200, 7, 150_0, 0, 0, 1_8.png")||win.floor!=3)throw new Exception("position");
 win.SelectMap(0);foreach(bool round in new[]{true,false}){win.o.round=round;var dv=new DrawingVisual();using(var dc=dv.RenderOpen())win.Paint(dc,400,400);var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap(400,400,96,96,PixelFormats.Pbgra32);bmp.Render(dv);var data=new byte[640000];bmp.CopyPixels(data,1600,0);Console.WriteLine("Circle="+round+" corner="+data[3]+" center="+data[320803]);if((round&&data[3]!=0)||data[320803]<100)throw new Exception("alpha");}Console.WriteLine(n+" layers OK");
 win.Resize();win.CreateHost();
 win.host.ShowInTaskbar=false;win.host.ShowActivated=false;win.host.Opacity=0;
 win.ShowInTaskbar=false;win.ShowActivated=false;win.Opacity=0;
 win.host.Show();win.timer.Start();
 if(win.IsVisible||!win.host.IsVisible)throw new Exception("startup");
 win.Toggle();win.host.WindowState=WindowState.Minimized;
 if(!win.IsVisible||!win.Topmost)throw new Exception("minimized");
 win.Toggle();
 if(win.IsVisible||!win.timer.IsEnabled||!win.Locate("test_215, 3, 145_0, 0, 0, 1_8.png"))throw new Exception("hidden tracking");
 win.Toggle();if(!win.IsVisible||win.floor!=2)throw new Exception("reopen");
 win.Toggle();win.timer.Stop();win.host.Close();Console.WriteLine("Main window and optional overlay OK");return;}
 var app=new Application();var overlay=new Overlay(false);app.MainWindow=overlay.host;app.ShutdownMode=ShutdownMode.OnMainWindowClose;app.Run(overlay.host);}
}




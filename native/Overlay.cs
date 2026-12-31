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
public class Map {public string name,svg,title,players;public double time,north;public int rotation;public double[][] bounds;public Spot[] points;public Layer[] floors;
 public double W{get{return rotation==180?bounds[0][0]-bounds[1][0]:bounds[1][1]-bounds[0][1];}}
 public double H{get{return rotation==180?bounds[1][1]-bounds[0][1]:bounds[0][0]-bounds[1][0];}}
 public Point XY(Spot p){
 if(rotation==90)return new Point(bounds[1][1]-p.z,bounds[0][0]-p.x);
 if(rotation==270)return new Point(p.z-bounds[0][1],p.x-bounds[1][0]);
 return new Point(bounds[0][0]-p.x,p.z-bounds[0][1]);}
}
public class Options {public int bits=56,map=0,w=420,h=310;public double opacity=1,zoom=3,left=40,top=60;public bool color=false,round=true,follow=true,names=true,exits=true,auto=true;}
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
 double scale=Math.Min(w/m.W,h/m.H)*(main ? .92*mainZoom:(located||!o.follow?o.zoom:1));
 Point center=main?mainCenter:this.center;if(main)mainScale=scale;else this.scale=scale;
 Vector delta=new Vector(mid.X-center.X*scale,mid.Y-center.Y*scale);
 d.PushTransform(new MatrixTransform(scale,0,0,scale,delta.X,delta.Y));d.DrawDrawing(scene);d.Pop();
 var taken=new List<Rect>();
 foreach(var p in m.points){
 var uv=m.XY(p);Point q=new Point(uv.X*scale,uv.Y*scale)+delta;
 int k=Array.IndexOf(keys,p.k);if(main&&k>=0&&Enabled(k)&&k!=0)Mark(d,q,k,p==focus);else if(!main&&o.exits&&p.k=="pmc"){d.DrawEllipse(Brushes.Cyan,new Pen(Brushes.Black,1.5),q,4,4);}
 if(o.names&&p.k=="label"&&(main||p.rank<16)){
 var label=new FormattedText(p.t,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Microsoft YaHei UI"),13,Brushes.White,1.0);
 var r=new Rect(q.X-label.Width/2-3,q.Y-10,label.Width+6,20);
 if(taken.Any(a=>a.IntersectsWith(r)))continue;taken.Add(r);
 d.DrawRoundedRectangle(B("#aa101010"),null,r,3,3);d.DrawText(label,new Point(r.X+3,r.Y+1));}}
 if(located){
 var q=new Point(player.X*scale,player.Y*scale)+delta;
 d.PushTransform(new TranslateTransform(q.X,q.Y));d.PushTransform(new RotateTransform(yaw));
 d.DrawGeometry(B("#7700ffff"),null,Geometry.Parse("M0 0L-23 -44H23Z"));
 d.DrawGeometry(Brushes.Cyan,new Pen(Brushes.White,1.6),Geometry.Parse("M0 -12L-8 8L0 5L8 8Z"));d.Pop();d.Pop();}
 if(main&&scale>0){
   var pen=new Pen(Brushes.Cyan,2);
   double meters=Math.Pow(10,Math.Floor(Math.Log10(125/scale)));
   if(meters*scale<25)meters*=5;else if(meters*scale<60)meters*=2;
   d.DrawLine(new Pen(Brushes.White,1),new Point(18,h-12),new Point(18+meters*scale,h-12));
   string caption=meters+" m";
   if(measuring){
    var pts=marks.Select(p=>new Point(p.X*scale,p.Y*scale)+delta).ToArray();
    foreach(var pt in pts)d.DrawEllipse(Brushes.Black,pen,pt,4,4);
    if(pts.Length==2)d.DrawLine(pen,pts[0],pts[1]);
    caption=pts.Length==2?(marks[1]-marks[0]).Length.ToString("F1")+" m":pts.Length==1?"点击终点":"点击起点";
   }
   d.DrawText(new FormattedText(caption,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Microsoft YaHei UI"),13,measuring?Brushes.Cyan:Brushes.White,1),new Point(18,h-33));
  }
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
 located=true;player=uv;if(o.follow)mainCenter=center=uv;
 var n=GetFloor(p);if(o.auto&&n!=floor){floor=n;Build();}
 RefreshMaps();return true;
 }catch(FormatException){return false;}}
 void Scan(){
 if(folder=="")return;
 try{var f=new DirectoryInfo(folder).EnumerateFiles("*.png").OrderByDescending(x=>x.LastWriteTimeUtc).FirstOrDefault();
 if(f==null||last==f.Name)return;last=f.Name;
 if(!Locate(f.Name))tray.ShowBalloonTip(2500,"UT-TFM","无法定位，请确认地图及截图文件名。",F.ToolTipIcon.Info);
 }catch(IOException){folder="";}catch(UnauthorizedAccessException){folder="";}finally{if(folder=="")RefreshMaps();}}
 void SelectMap(int i){focus=null;placing=measuring=false;marks.Clear();o.map=i;m=maps[i];mainZoom=1;mainCenter=center=new Point(m.W/2,m.H/2);floor=1;located=false;Build();}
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
 Button toggleButton,connectButton;
 TextBlock status;
 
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

 static readonly string[] keys={"label","pmc","scav","transit","spawn","boss","key","power"};
 static readonly string[] labels={"地点名称","PMC 撤离点","SCAV 撤离点","转移点","PMC 出生点","BOSS 刷新区","钥匙房","电源开关"};
 static readonly string[] symbols={"◎","⇥","⇥","⇄","▲","☠","⚿","ϟ"};
 bool Enabled(int i){return i==0?o.names:i==1?o.exits:(o.bits&(1<<i))!=0;}
 void SetLayer(int i,bool on){if(i==0)o.names=on;else if(i==1)o.exits=on;else if(on)o.bits|=1<<i;else o.bits&=~(1<<i);}
 Button[] rows=new Button[10];
 Button card,all,manual,maxBtn;
 TextBlock hint,dial,coords;
 StackPanel floors;
 TextBox query;
 Spot focus;
 bool placing,measuring;
 Button ruler;
 List<Point> marks=new List<Point>();
 static Geometry KeyIcon(){return Geometry.Parse("M0 15 L8 7 M3 12 L6 15 M5 10 L7 12 M8 7 A4 4 0 1 1 8.01 7.01");}
 void Mark(DrawingContext dc,Point q,int i,bool selected){
  var ink=selected||i==1?Brushes.Cyan:Brushes.LightGray;
  if(i==4&&!selected){
   dc.PushTransform(new TranslateTransform(q.X,q.Y));
   dc.DrawGeometry(ink,new Pen(Brushes.Black,1.5),Geometry.Parse("M0 -9 L-7 6 0 3 7 6Z"));dc.Pop();return;}
  dc.DrawRoundedRectangle(B("#ec111111"),new Pen(ink,selected?2:1),new Rect(q.X-11,q.Y-11,22,22),i==1?4:11,i==1?4:11);
  if(i==6&&!selected){dc.PushTransform(new TranslateTransform(q.X-7,q.Y-7));dc.DrawGeometry(null,new Pen(ink,1.7),KeyIcon());dc.Pop();return;}
  var text=new FormattedText(selected?"◎":symbols[i],CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI Symbol"),16,ink,1);
  dc.DrawText(text,new Point(q.X-text.Width/2,q.Y-text.Height/2));
 }
 TextBlock Txt(string t,double size,Brush b){
  return new TextBlock{Text=t,FontSize=size,Foreground=b,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};
 }
 void RefreshMaps(){
  InvalidateVisual();if(canvas==null)return;
  canvas.InvalidateVisual();
  toggleButton.Content=IsVisible?"▣  关闭浮窗":"▣  置顶浮窗";
  Active(toggleButton,IsVisible);
  connectButton.Content=folder==""?"▱  连接截图目录":"断开连接";
  status.Text=folder==""?"●  未连接":located?"●  已定位":"●  等待截图";
  status.Foreground=folder==""?Brushes.Silver:Brushes.Cyan;
  var info=new StackPanel();
  var title=Txt(m.name+"   ﹀",23,Brushes.White);title.FontWeight=FontWeights.Bold;info.Children.Add(title);
  info.Children.Add(Txt(m.title.ToUpperInvariant(),12,Brushes.Cyan));
  info.Children.Add(Txt("\n◷  "+m.time+" 分钟      ♙  "+m.players+" 人",12,Brushes.White));
  card.Content=info;
  floors.Children.Clear();
  foreach(var f in m.floors){
   var b=Tool(floors,f.n<0?"B1":f.n+"F",()=>{floor=f.n;o.auto=false;Build();});
   Active(b,floor==f.n);b.ToolTip="手动切层，右键设置可恢复自动切层";
  }
  dial.RenderTransform=new RotateTransform(m.north-m.rotation);
  hint.Text=located?"已定位至 "+m.name+"  ·  "+(floor<0?"B1":floor+"F"):folder==""?"连接截图目录后，在游戏内截图即可更新位置。":"等待游戏内截图…";
  manual.Content=placing?"点击地图定位 · Esc 取消":"⊕   手动定位";
  Active(ruler,measuring);canvas.Cursor=placing||measuring?Cursors.Cross:Cursors.Hand;
  all.Content=Enumerable.Range(0,8).Any(Enabled)?"全部隐藏":"全部显示";
  for(int i=0;i<10;i++){
   bool on=i==8?o.follow:i==9?o.color:Enabled(i);
   var row=new DockPanel();
   var track=new Border{CornerRadius=new CornerRadius(10),Width=32,Height=17,Background=on?Brushes.Cyan:Brushes.DimGray,Child=new System.Windows.Shapes.Ellipse{Fill=on?Brushes.Black:Brushes.LightGray,Width=13,Height=13,Margin=new Thickness(2),HorizontalAlignment=on?HorizontalAlignment.Right:HorizontalAlignment.Left}};
   DockPanel.SetDock(track,Dock.Right);row.Children.Add(track);
   if(i<8){var count=Txt(m.points.Count(x=>x.k==keys[i])+"   ",12,Brushes.DarkGray);DockPanel.SetDock(count,Dock.Right);row.Children.Add(count);}
   var icon=Txt(i<8?symbols[i]:"",17,on?Brushes.Cyan:Brushes.Gray);icon.Width=i<8?29:0;icon.FontFamily=new FontFamily("Segoe UI Symbol");if(i==6)row.Children.Add(new System.Windows.Shapes.Path{Data=KeyIcon(),Stroke=icon.Foreground,StrokeThickness=1.6,Width=29,Height=17});else row.Children.Add(icon);
   row.Children.Add(Txt(i<8?labels[i]:i==8?"自动跟随":"彩色地图",14,on?Brushes.White:Brushes.Silver));
   rows[i].Content=row;
  }
 }
 void Toggle(){if(IsVisible)Hide();else Show();RefreshMaps();}
 void Restore(){if(host.WindowState==WindowState.Minimized)host.WindowState=WindowState.Normal;host.Activate();}
 void Active(Button b,bool on){b.Background=on?Brushes.Cyan:B("#232323");b.Foreground=on?Brushes.Black:Brushes.White;}
 Button Tool(Panel bar,string title,Action action){
  var btn=new Button{Content=title,Padding=new Thickness(10,0,10,0),Height=35,Margin=new Thickness(1),FontSize=13,Cursor=Cursors.Hand};
  Active(btn,false);
  btn.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Border Name='edge' BorderThickness='1' BorderBrush='#12ffffff' Background='{TemplateBinding Background}' CornerRadius='3' Padding='{TemplateBinding Padding}'><ContentPresenter VerticalAlignment='Center' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='edge' Property='BorderBrush' Value='Cyan'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='edge' Property='Opacity' Value='0.65'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
  btn.Click+=(sender,e)=>{action();if(!ending){RefreshMaps();Save();}};bar.Children.Add(btn);return btn;
 }
 void Maximize(){host.WindowState=host.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;}
 void Find(){
  var s=query.Text.Trim();var list=new ContextMenu{Background=B("#171717"),PlacementTarget=query,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,MaxHeight=350};
  foreach(var p in m.points.Where(x=>!string.IsNullOrEmpty(x.t)&&x.t.IndexOf(s,StringComparison.OrdinalIgnoreCase)>=0)){
   int i=Array.IndexOf(keys,p.k);
   Item(list,labels[i]+"   "+p.t,()=>{focus=p;SetLayer(i,true);mainCenter=m.XY(p);mainZoom=3;floor=GetFloor(p);Build();});
  }
  if(list.Items.Count==0)Item(list,"未找到匹配地点",null);
  list.IsOpen=true;
 }

 void CreateHost(){
  var layout=new DockPanel();
  host=new Window{Title="UT-TFM · 塔科夫实时地图",Width=Math.Min(1380,SystemParameters.WorkArea.Width),Height=Math.Min(890,SystemParameters.WorkArea.Height),MinWidth=800,MinHeight=530,WindowStyle=WindowStyle.None,Background=B("#111111"),Content=layout,WindowStartupLocation=WindowStartupLocation.CenterScreen,FontFamily=new FontFamily("Microsoft YaHei UI")};
  System.Windows.Shell.WindowChrome.SetWindowChrome(host,new System.Windows.Shell.WindowChrome{CaptionHeight=58,ResizeBorderThickness=new Thickness(5),GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false});
  var top=new DockPanel{Height=63,Background=B("#090909")};DockPanel.SetDock(top,Dock.Top);layout.Children.Add(top);
  var bar=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(4,5,7,0)};
  System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(bar,true);
  DockPanel.SetDock(bar,Dock.Right);top.Children.Add(bar);
  toggleButton=Tool(bar,"",Toggle);
  status=Txt("",12,Brushes.Gray);status.Margin=new Thickness(13,0,13,0);bar.Children.Add(status);
  connectButton=Tool(bar,"",()=>{if(folder=="")Connect();else{folder="";SelectMap(o.map);}});Active(connectButton,true);
  Tool(bar,"?",()=>MessageBox.Show(host,"选择地图并连接游戏截图目录，每次截图刷新位置。\nP 切换浮窗，/ 搜索，Enter 查看结果。\n拖动平移，滚轮缩放。右键打开更多设置。","UT-TFM")).ToolTip="操作说明";
  Tool(bar,"⚙",Menu).ToolTip="设置";
  Tool(bar,"─",()=>host.WindowState=WindowState.Minimized).ToolTip="最小化";
  maxBtn=Tool(bar,"□",Maximize);maxBtn.ToolTip="最大化 / 还原";
  host.StateChanged+=(s,e)=>maxBtn.Content=host.WindowState==WindowState.Maximized?"❐":"□";
  var close=Tool(bar,"✕",()=>host.Close());close.ToolTip="关闭程序";close.MouseEnter+=(s,e)=>close.Background=Brushes.Firebrick;close.MouseLeave+=(s,e)=>Active(close,false);
  var wash=new DrawingGroup();using(var brush=wash.Open()){
   brush.DrawRectangle(Brushes.Black,null,new Rect(0,0,1000,63));
   var random=new Random(8);
   for(int i=0;i<65;i++){
    var path=new StreamGeometry();using(var g=path.Open()){
     g.BeginFigure(new Point(210,50),false,false);
     for(int x=215;x<785;x+=4)g.LineTo(new Point(x,43+(Math.Sin(x*.031)+Math.Cos(x*.046))*7-(i*.34+random.Next(6))*Math.Sin((x-210)*.00546)),true,false);
    }brush.DrawGeometry(null,new Pen(B("#0c999999"),1.6),path);
   }
  }top.Background=new DrawingBrush(wash);
  var brand=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(19,0,0,0)};top.Children.Add(brand);
  brand.Children.Add(new Image{Source=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location).Handle,Int32Rect.Empty,System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions()),Width=39,Height=39});
  foreach(string t in new[]{"  UT - ","TFM","    │    塔 科 夫 实 时 地 图"}){var part=Txt(t,t.Length>8?14:21,t=="TFM"?Brushes.Cyan:Brushes.White);part.FontWeight=FontWeights.Bold;part.TextWrapping=TextWrapping.NoWrap;brand.Children.Add(part);}
  var side=new StackPanel{Margin=new Thickness(14)};
  var scroll=new ScrollViewer{Content=side,Width=258,Background=B("#181818"),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};layout.Children.Add(scroll);
  card=Tool(side,"",()=>{var list=new ContextMenu{Background=B("#181818"),PlacementTarget=card,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom};for(int i=0;i<maps.Length;i++){int j=i;Item(list,maps[j].name+"    "+maps[j].title,()=>SelectMap(j),j==o.map);}list.IsOpen=true;});
  card.Height=112;card.HorizontalContentAlignment=HorizontalAlignment.Left;
  var img=new System.Windows.Media.Imaging.BitmapImage();img.BeginInit();img.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;img.StreamSource=Assembly.GetExecutingAssembly().GetManifestResourceStream("industrial.jpg");img.EndInit();
  var art=new DrawingGroup();using(var dc=art.Open()){var rect=new Rect(0,0,224,112);dc.DrawImage(new System.Windows.Media.Imaging.FormatConvertedBitmap(img,PixelFormats.Gray8,null,0),rect);dc.DrawRectangle(new LinearGradientBrush(Color.FromArgb(220,0,0,0),Color.FromArgb(50,0,0,0),-40),null,rect);}
  card.Background=new DrawingBrush(art);

  var line=new DockPanel{Margin=new Thickness(0,11,0,12)};side.Children.Add(line);
  var search=Tool(line,"⌕",Find);DockPanel.SetDock(search,Dock.Right);
  query=new TextBox{Height=35,Background=B("#101010"),Foreground=Brushes.White,CaretBrush=Brushes.Cyan,BorderBrush=B("#333333"),Padding=new Thickness(8,0,0,0),VerticalContentAlignment=VerticalAlignment.Center,ToolTip="输入关键词后按 Enter"};
  var box=new Grid();line.Children.Add(box);box.Children.Add(query);var placeholder=Txt("   搜索地点、撤离点、钥匙…",12,Brushes.Gray);placeholder.IsHitTestVisible=false;box.Children.Add(placeholder);
  query.TextChanged+=(s,e)=>{placeholder.Visibility=query.Text==""?Visibility.Visible:Visibility.Hidden;focus=null;canvas.InvalidateVisual();};
  query.KeyDown+=(s,e)=>{if(e.Key==Key.Enter)Find();};
  var heading=new DockPanel();side.Children.Add(heading);
  all=Tool(heading,"",()=>{bool show=!Enumerable.Range(0,8).Any(Enabled);for(int i=0;i<8;i++)SetLayer(i,show);focus=null;});DockPanel.SetDock(all,Dock.Right);heading.Children.Add(Txt(" ◈   地 图 图 层",16,Brushes.White));
  for(int i=0;i<10;i++){
   if(i==8){var pos=Txt(" ◎   我 的 位 置",16,Brushes.White);pos.Margin=new Thickness(0,18,0,10);side.Children.Add(pos);hint=Txt("",13,Brushes.Silver);side.Children.Add(hint);}
   int j=i;rows[i]=Tool(side,"",()=>{if(j==9){o.color=!o.color;Build();}else if(j==8){o.follow=!o.follow;if(o.follow&&located)mainCenter=center=player;}else{SetLayer(j,!Enabled(j));focus=null;}});
   rows[i].Height=38;rows[i].HorizontalContentAlignment=HorizontalAlignment.Stretch;rows[i].Background=Brushes.Transparent;
  }
  manual=Tool(side,"",()=>{measuring=false;marks.Clear();placing=!placing;});
  var area=new Grid{ClipToBounds=true};layout.Children.Add(area);
  var grid=new DrawingGroup();using(var dc=grid.Open()){
   dc.DrawRectangle(B("#191919"),new Pen(B("#282828"),1),new Rect(0,0,100,100));
   for(int i=0;i<6;i++){var path=Geometry.Parse("M0 50 Q25 27 50 50 T100 50");dc.PushTransform(new TranslateTransform(0,i*12-30));dc.DrawGeometry(null,new Pen(B("#202020"),1),path);dc.Pop();}
  }
  area.Background=new DrawingBrush(grid){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,130,130)};
  canvas=new MainView{owner=this,ClipToBounds=true};area.Children.Add(canvas);
  var tabs=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(14)};area.Children.Add(tabs);
  Tool(tabs,"◧",()=>scroll.Visibility=scroll.IsVisible?Visibility.Collapsed:Visibility.Visible).ToolTip="收起 / 展开侧栏";
  floors=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(8,0,0,0)};tabs.Children.Add(floors);
  dial=Txt("N\n▲\n▽",16,Brushes.Cyan);dial.TextAlignment=TextAlignment.Center;dial.RenderTransformOrigin=new Point(.5,.5);dial.Margin=new Thickness(20);dial.VerticalAlignment=VerticalAlignment.Top;dial.HorizontalAlignment=HorizontalAlignment.Right;area.Children.Add(dial);
  var tools=new StackPanel{VerticalAlignment=VerticalAlignment.Bottom,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(16,16,16,38)};area.Children.Add(tools);
  Tool(tools,"⛶",Maximize).ToolTip="最大化 / 还原";
  Tool(tools,"▣",()=>{mainCenter=new Point(m.W/2,m.H/2);mainZoom=1;focus=null;}).ToolTip="全图";
  ruler=Tool(tools,"∕",()=>{placing=false;measuring=!measuring;marks.Clear();});ruler.ToolTip="测距 · 依次点击两点，Esc 退出";
  Tool(tools,"⊕",()=>{measuring=false;marks.Clear();if(located)mainCenter=player;else placing=true;}).ToolTip="我的位置";
  Tool(tools,"＋",()=>mainZoom=Math.Min(16,mainZoom*1.25)).ToolTip="放大";
  Tool(tools,"－",()=>{mainZoom=Math.Max(1,mainZoom/1.25);if(mainZoom==1)mainCenter=new Point(m.W/2,m.H/2);}).ToolTip="缩小";
  coords=Txt("Tarkov.dev  ·  Shebuka",12,Brushes.Cyan);coords.Margin=new Thickness(165,0,0,10);coords.VerticalAlignment=VerticalAlignment.Bottom;coords.IsHitTestVisible=false;area.Children.Add(coords);
  canvas.MouseMove+=(s,e)=>{var p=mainCenter+(e.GetPosition(canvas)-new Point(canvas.ActualWidth/2,canvas.ActualHeight/2))/mainScale;
   double x=m.rotation==90?m.bounds[0][0]-p.Y:m.rotation==270?m.bounds[1][0]+p.Y:m.bounds[0][0]-p.X;
   double z=m.rotation==90?m.bounds[1][1]-p.X:m.rotation==270?m.bounds[0][1]+p.X:m.bounds[0][1]+p.Y;
   coords.Text=String.Format("X  {0:F1}    Z  {1:F1}      /      {2:F1}×        ·    Tarkov.dev  /  Shebuka",x,z,mainZoom);};
  Point initial=new Point(),basePoint=new Point();
  canvas.MouseLeftButtonDown+=(s,e)=>{if(measuring){if(marks.Count==2)marks.Clear();marks.Add(mainCenter+(e.GetPosition(canvas)-new Point(canvas.ActualWidth/2,canvas.ActualHeight/2))/mainScale);canvas.InvalidateVisual();return;}if(placing){player=mainCenter+(e.GetPosition(canvas)-new Point(canvas.ActualWidth/2,canvas.ActualHeight/2))/mainScale;located=true;placing=false;yaw=0;if(o.follow)center=player;RefreshMaps();return;}Keyboard.ClearFocus();initial=e.GetPosition(canvas);basePoint=mainCenter;canvas.CaptureMouse();};
  canvas.MouseLeftButtonUp+=(s,e)=>canvas.ReleaseMouseCapture();
  canvas.MouseMove+=(s,e)=>{if(canvas.IsMouseCaptured&&mainScale>0){var p=basePoint-(e.GetPosition(canvas)-initial)/mainScale;mainCenter=new Point(Math.Max(0,Math.Min(m.W,p.X)),Math.Max(0,Math.Min(m.H,p.Y)));canvas.InvalidateVisual();}};
  canvas.MouseWheel+=(s,e)=>{double old=mainZoom;mainZoom=Math.Min(16,Math.Max(1,old*Math.Pow(1.25,Math.Sign(e.Delta))));var v=e.GetPosition(canvas)-new Point(canvas.ActualWidth/2,canvas.ActualHeight/2);mainCenter+=v*((1-old/mainZoom)/mainScale);if(mainZoom==1)mainCenter=new Point(m.W/2,m.H/2);canvas.InvalidateVisual();};
  canvas.MouseRightButtonUp+=(s,e)=>Menu();
  host.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){placing=measuring=false;marks.Clear();Keyboard.ClearFocus();RefreshMaps();}if(query.IsKeyboardFocused)return;if(e.Key==Key.OemQuestion){query.Focus();e.Handled=true;}if(e.Key==Key.P&&!e.IsRepeat){Toggle();e.Handled=true;}};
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
 win.o.color=false;win.Build();win.host.Show();win.timer.Start();win.host.UpdateLayout();
 if(win.host.WindowStyle!=WindowStyle.None||win.rows.Length!=10)throw new Exception("chrome");
 if(args.Contains("--preview")){
 var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap(920,594,64,64,PixelFormats.Pbgra32);
 bmp.Render((Visual)win.host.Content);var enc=new System.Windows.Media.Imaging.PngBitmapEncoder();enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));using(var stream=File.Create("preview.png"))enc.Save(stream);}
 win.Maximize();if(win.host.WindowState!=WindowState.Maximized)throw new Exception("maximize");
 win.Maximize();if(win.host.WindowState!=WindowState.Normal)throw new Exception("restore");
 foreach(var map in maps)win.SelectMap(Array.IndexOf(maps,map));win.SelectMap(0);
 if(win.IsVisible||!win.host.IsVisible)throw new Exception("startup");
 win.Toggle();win.host.WindowState=WindowState.Minimized;
 if(!win.IsVisible||!win.Topmost)throw new Exception("minimized");
 win.Toggle();
 if(win.IsVisible||!win.timer.IsEnabled||!win.Locate("test_215, 3, 145_0, 0, 0, 1_8.png"))throw new Exception("hidden tracking");
 win.Toggle();if(!win.IsVisible||win.floor!=2)throw new Exception("reopen");
 win.Toggle();win.timer.Stop();win.host.Close();Console.WriteLine("Main window and optional overlay OK");return;}
 var app=new Application();var overlay=new Overlay(false);app.MainWindow=overlay.host;app.ShutdownMode=ShutdownMode.OnMainWindowClose;app.Run(overlay.host);}
}

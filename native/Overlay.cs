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
public class Spot {public int stairFloor;public double[][] outline;public Geometry area;public string zone;public double x,y,z; public string k,t;public int rank;}
public class Layer {public int n; public string id;public object[][] regions;}
public class Map {public string id;public GeometryGroup[] risks;public string name,svg,title,players;public double time,north;public int rotation;public double[][] bounds;public Spot[] points;public Layer[] floors;
 public double W{get{return rotation==180?bounds[0][0]-bounds[1][0]:bounds[1][1]-bounds[0][1];}}
 public double H{get{return rotation==180?bounds[1][1]-bounds[0][1]:bounds[0][0]-bounds[1][0];}}
 public Point XY(Spot p){
 if(rotation==90)return new Point(bounds[1][1]-p.z,bounds[0][0]-p.x);
 if(rotation==270)return new Point(p.z-bounds[0][1],p.x-bounds[1][0]);
 return new Point(bounds[0][0]-p.x,p.z-bounds[0][1]);}
}
public class Goal {public string questId;public int map,level;public string name;public bool pinned,done;public double x,y;}
public class Appearance {
 public int width=280,row=37,font=14,place=13,badge=12,spacing=55,fade=65,tint;
 public bool counts=true,compass=true,texture=true,mini=true,onlyFloor,hideDone,shortCard;
 public void Normalize(){
  width=Math.Max(260,Math.Min(380,width));row=Math.Max(30,Math.Min(50,row));font=Math.Max(12,Math.Min(17,font));
  place=Math.Max(10,Math.Min(21,place));badge=Math.Max(10,Math.Min(18,badge));spacing=Math.Max(0,Math.Min(130,spacing));
  fade=Math.Max(15,Math.Min(100,fade));tint=Math.Max(0,Math.Min(3,tint));
 }
}
public class Options {public string logPath,logScope;public long since;public bool useLog;public bool hideJournal,trackedMap;public Appearance look=new Appearance();public bool showTasks=true;public bool showStairs=true;public int riskLayers=7;public bool satellite;public List<Goal> goals=new List<Goal>();public int mode,angle;public bool locked,rim;public int diameter,shade,pov=30;public int bits=56,map=0,w=420,h=310;public double opacity=1,zoom=3,left=40,top=60;public bool color=false,round=true,follow=true,names=true,exits=true,auto=true;}
class Overlay:Window{
 [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetWindowLongPtrW",SetLastError=true)]
 static extern IntPtr WindowFlags(IntPtr window,int index);
 [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SetWindowLongPtrW",SetLastError=true)]
 static extern IntPtr ChangeFlags(IntPtr window,int index,IntPtr flags);
 bool pass;
 void PassClicks(bool enabled){
  var handle=new System.Windows.Interop.WindowInteropHelper(this).Handle;
  pass=enabled;
  if(handle!=IntPtr.Zero){
   const long transparent=0x20;
   long flags=WindowFlags(handle,-20).ToInt64();
   if(enabled&&IsMouseCaptured)ReleaseMouseCapture();
   ChangeFlags(handle,-20,new IntPtr(enabled?flags|transparent:flags&~transparent));
   pass=(WindowFlags(handle,-20).ToInt64()&transparent)!=0;
   if(pass!=enabled&&tray!=null)tray.ShowBalloonTip(3000,"UT-TFM","穿透切换失败，请关闭浮窗后重试",F.ToolTipIcon.Warning);
  }
  RefreshMaps();
 }
 double Angle(){
  if(o.mode==1)return m.rotation-m.north;
  if(o.mode==2)return located?-yaw:0;
  return o.angle;
 }
 Vector Unturn(Vector v){var r=Matrix.Identity;r.Rotate(-Angle());return r.Transform(v);}
 Point World(Point p){return mainCenter+Unturn(p-new Point(canvas.ActualWidth/2,canvas.ActualHeight/2))/mainScale;}
 Goal dropping;
 Button goalsButton;
 IEnumerable<Goal> LocalGoals(){return o.goals.Where(g=>g.map==o.map);}

 public class ObjectivePin {public string map,step;public double x,y,z;}
 public class Quest {
  public string id,name,en,trader;public int level,xp;public string[] maps,steps,requires;public ObjectivePin[] pins;
  public override string ToString(){return name;}
 }
 public class Catalog {public int version;public string updated,source;public Quest[] tasks;}
 static string dbPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"UT-TFM.tasks.json");
 static Catalog catalog;
 static Catalog ParseDB(string raw){
  var db=new JavaScriptSerializer{MaxJsonLength=5000000,RecursionLimit=18}.Deserialize<Catalog>(raw);
  DateTime day;
  if(db==null||db.version!=1||!DateTime.TryParseExact(db.updated,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out day)||db.tasks==null||db.tasks.Length<300||db.tasks.Length>5000)throw new InvalidDataException();
  var seen=new HashSet<string>();
  foreach(var q in db.tasks){
   if(q==null||String.IsNullOrWhiteSpace(q.id)||!seen.Add(q.id)||String.IsNullOrWhiteSpace(q.name)||String.IsNullOrWhiteSpace(q.trader)||q.en==null||q.maps==null||q.steps==null||q.requires==null||q.pins==null||q.pins.Any(p=>p==null||p.map==null||Double.IsNaN(p.x+p.y+p.z)||Double.IsInfinity(p.x+p.y+p.z)))throw new InvalidDataException();
  }
  return db;
 }

 public class Changes {public string time;public string[] added,removed,changed;}
 public class SyncInfo {public int version,count;public string sha256,published,checkedAt;public string[] checks;public Changes[] history;}
 public class Snapshot {public string body,hash;public SyncInfo meta;public bool paused;}
 static Snapshot current;
 static readonly string syncPath=dbPath+".snapshot";
 static readonly string rollbackPath=dbPath+".previous";
 static readonly JavaScriptSerializer syncJson=new JavaScriptSerializer{MaxJsonLength=12000000,RecursionLimit=24};
 static string Digest(string text){
  using(var sha=System.Security.Cryptography.SHA256.Create())
   return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text))).Replace("-","").ToLowerInvariant();
 }
 static SyncInfo Metadata(string raw){
  var meta=syncJson.Deserialize<SyncInfo>(raw.Replace("\"checked\":","\"checkedAt\":"));
  DateTime t;
  if(meta==null||meta.version!=1||meta.count<300||meta.count>5000||meta.sha256==null||!Regex.IsMatch(meta.sha256,"^[a-f0-9]{64}$")||!DateTime.TryParse(meta.checkedAt,out t)||!DateTime.TryParse(meta.published,out t)||meta.history==null||meta.checks==null||meta.history.Any(v=>v==null||v.added==null||v.removed==null||v.changed==null))throw new InvalidDataException();
  return meta;
 }
 static Catalog ValidateSnapshot(Snapshot snap){
  if(snap==null||snap.body==null||snap.hash!=Digest(snap.body))throw new InvalidDataException();
  var db=ParseDB(snap.body);
  if(snap.meta!=null){
   var info=Metadata(syncJson.Serialize(snap.meta));
   if(info.count!=db.tasks.Length||info.sha256!=snap.hash)throw new InvalidDataException();
  }
  return db;
 }
 static Snapshot ReadSnapshot(string path){
  if(!File.Exists(path)||new FileInfo(path).Length>11000000)return null;
  try{
   var snap=syncJson.Deserialize<Snapshot>(File.ReadAllText(path));ValidateSnapshot(snap);return snap;
  }catch(Exception){return null;}
 }
 static void LoadDB(){
  var body=Read("tasks.json");
  var built=new Snapshot{body=body,hash=Digest(body)};
  try{var meta=Metadata(Read("sync.json"));if(meta.sha256==built.hash)built.meta=meta;}catch(Exception){}
  current=ReadSnapshot(syncPath)??ReadSnapshot(rollbackPath);
  if(current==null){
   current=built;
   try{
    if(File.Exists(dbPath)&&new FileInfo(dbPath).Length<4900000){
     var raw=File.ReadAllText(dbPath);
     if(String.CompareOrdinal(ParseDB(raw).updated,ParseDB(body).updated)>0)current=new Snapshot{body=raw,hash=Digest(raw)};
    }
   }catch(Exception){}
  }
  if(!current.paused&&String.CompareOrdinal(ParseDB(current.body).updated,ParseDB(body).updated)<0)current=built;
  catalog=ValidateSnapshot(current);
 }
 static void AtomicSave(string path,Snapshot snapshot){
  var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{
   File.WriteAllText(tmp,syncJson.Serialize(snapshot));
   if(ReadSnapshot(tmp)==null)throw new InvalidDataException();
   if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 static string GetPublicFile(string name,int limit){
  var request=(System.Net.HttpWebRequest)System.Net.WebRequest.Create("https://raw.githubusercontent.com/Huh-DIETHGOD/UT-TFM/main/data/"+name);
  request.Timeout=12000;request.ReadWriteTimeout=12000;request.UserAgent="UT-TFM";request.AllowAutoRedirect=false;
  using(var response=request.GetResponse())
  using(var input=response.GetResponseStream())
  using(var data=new MemoryStream()){
   byte[] buf=new byte[16384];int n;
   while((n=input.Read(buf,0,buf.Length))>0){if(data.Length+n>limit)throw new InvalidDataException();data.Write(buf,0,n);}
   return new System.Text.UTF8Encoding(false,true).GetString(data.ToArray());
  }
 }
 static Snapshot FetchLatest(Snapshot old,Func<string,int,string> get){
  var meta=Metadata(get("sync.json",1500000));
  if(old.meta!=null&&String.CompareOrdinal(meta.checkedAt,old.meta.checkedAt)<0)throw new InvalidDataException();
  var next=new Snapshot{hash=meta.sha256,meta=meta,body=old.hash==meta.sha256?old.body:get("tasks.json",4900000)};
  var validated=ValidateSnapshot(next);
  if(String.CompareOrdinal(validated.updated,ParseDB(old.body).updated)<0)throw new InvalidDataException();
  return next;
 }
 string syncStatus="";
 Action catalogChanged;
 void CheckCatalog(bool manual){
  if(downloading||(!manual&&current.paused))return;
  downloading=true;syncStatus="正在检查 GitHub…";if(catalogChanged!=null)catalogChanged();if(!downloading)RefreshMaps();
  var old=current;
  System.Threading.ThreadPool.QueueUserWorkItem(_=>{
   Snapshot next=null;Catalog ready=null;
   try{
    var candidate=FetchLatest(old,GetPublicFile);ready=ValidateSnapshot(candidate);
    if(old.hash!=candidate.hash)AtomicSave(rollbackPath,old);
    if(old.meta==null||old.meta.checkedAt!=candidate.meta.checkedAt||old.paused||old.hash!=candidate.hash)AtomicSave(syncPath,candidate);
    next=candidate;
   }catch(Exception){}
   if(Dispatcher.HasShutdownStarted)return;
   Dispatcher.BeginInvoke(new Action(()=>{
    downloading=false;
    if(next==null)syncStatus="检查失败 · 保留本地库";
    else{current=next;catalog=ready;syncStatus=old.hash==next.hash?"与仓库一致":"已更新";}
    if(catalogChanged!=null)catalogChanged();if(!downloading)RefreshMaps();
   }));
  });
 }
 static string LocalTime(string raw){
  DateTime t;
  return raw!=null&&raw.Length>10&&DateTime.TryParse(raw,null,DateTimeStyles.RoundtripKind,out t)?t.ToLocalTime().ToString("yyyy-MM-dd HH:mm"):raw;
 }
 void History(Window parent){
  var info=current.meta;
  var prev=ReadSnapshot(rollbackPath);
  var body=new StackPanel{Margin=new Thickness(18)};
  var win=new Window{Title="任务库版本与记录",Owner=parent,WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=575,Height=485,Background=B("#141414"),Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},FontFamily=parent.FontFamily};
  body.Children.Add(Txt("任务库   /   "+current.hash.Substring(0,10)+"    ·    "+catalog.tasks.Length+" 条",18,Brushes.Cyan));
  Caption(body,"上游检查    "+(info==null?"未知":LocalTime(info.checkedAt))+"\n数据发布    "+(info==null?catalog.updated:LocalTime(info.published))+"\n"+(current.paused?"已暂停自动更新，点击「恢复更新」重新同步。":"启动时自动检查，个人进度保存在本机。"));
  if(prev!=null&&!current.paused&&!downloading&&prev.hash!=current.hash){
   Tool(body,"回退至 "+ParseDB(prev.body).updated+"  ·  "+prev.hash.Substring(0,10),()=>{
    try{
     var restored=ValidateSnapshot(prev);prev.paused=true;AtomicSave(syncPath,prev);current=prev;catalog=restored;syncStatus="已回退";win.Close();if(catalogChanged!=null)catalogChanged();if(!downloading)RefreshMaps();
    }catch(Exception){MessageBox.Show(win,"无法恢复旧版，当前版本已保留。");}
   });
  }else Caption(body,"暂无可回退的其他版本，或正在同步。");
  if(info!=null){
   Caption(body,"数据源抽检 · 仅提示差异，不自动改写任务");
   foreach(string check in info.checks)body.Children.Add(Txt(check,13,Brushes.Silver));
   foreach(var log in info.history){
    Caption(body,LocalTime(log.time)+"    新增 "+log.added.Length+"    修改 "+log.changed.Length+"    删除 "+log.removed.Length);
    if(log.added.Length+log.changed.Length+log.removed.Length==0)body.Children.Add(Txt("初始基线",13,Brushes.Silver));
    foreach(string t in log.added)body.Children.Add(Txt("＋  "+t,13,Brushes.Cyan));
    foreach(string t in log.changed)body.Children.Add(Txt("~  "+t,13,Brushes.White));
    foreach(string t in log.removed)body.Children.Add(Txt("−  "+t,13,Brushes.LightSalmon));
   }
  }
  win.ShowDialog();
 }
 static string MapKey(string key){
  switch(key){
   case "ground-zero-21":case "ground-zero-tutorial":return "ground-zero";
   case "night-factory":return "factory";
   case "the-lab-dark":return "the-lab";
   default:return key;
  }
 }
 static string MapTitle(string key){
  var area=maps.FirstOrDefault(v=>v.id==MapKey(key));
  if(area!=null)return area.name;
  switch(key){case "the-labyrinth":return "迷宫";case "icebreaker":return "破冰船";case "end-of-the-line":return "终点";default:return key;}
 }
 static int PinMap(ObjectivePin p){
  int i=Array.FindIndex(maps,v=>v.id==MapKey(p.map));if(i<0)return -1;
  var area=maps[i];var uv=area.XY(new Spot{x=p.x,z=p.z});
  return uv.X>=0&&uv.X<=area.W&&uv.Y>=0&&uv.Y<=area.H?i:-1;
 }
 Goal ImportGoal(Quest q,ObjectivePin pin){
  int index=pin==null?o.map:PinMap(pin);
  if(index<0)return null;
  var point=pin==null?null:new Spot{x=pin.x,y=pin.y,z=pin.z};
  var pos=point==null?new Point():maps[index].XY(point);
  var found=o.goals.FirstOrDefault(g=>g.questId==q.id&&g.map==index&&(pin==null||(g.pinned&&Math.Abs(g.x-pos.X)<.01&&Math.Abs(g.y-pos.Y)<.01)));
  if(found!=null)return found;
  if(index!=o.map)SelectMap(index);
  var goal=new Goal{questId=q.id,name=q.name,map=index,level=point==null?floor:LevelAt(maps[index],point),x=pos.X,y=pos.Y,pinned=pin!=null};
  if(pin!=null&&q.pins.Length>1)goal.name+=" #"+(Array.IndexOf(q.pins,pin)+1);
  o.goals.Add(goal);return goal;
 }
 bool downloading;
 Window dbWindow;
 void OpenCatalog(){OpenCatalogFor(null);}
 void OpenCatalogFor(List<TaskMarker> nearby,string preferred=null){
  Dismiss();Restore();
  if(dbWindow!=null){dbWindow.Activate();return;}
  var root=new DockPanel{Margin=new Thickness(18)};
  var win=new Window{Owner=host,Title="UT-TFM  ·  任务库",Width=Math.Min(1020,SystemParameters.WorkArea.Width),Height=Math.Min(710,SystemParameters.WorkArea.Height),MinWidth=680,MinHeight=450,AllowsTransparency=true,Content=Frame(root,"#101214",new Thickness(0)),Background=Brushes.Transparent,FontFamily=host.FontFamily,WindowStyle=WindowStyle.None,WindowStartupLocation=WindowStartupLocation.CenterOwner};
  DarkScroll(root);dbWindow=win;win.Closed+=(s,e)=>{dbWindow=null;catalogChanged=null;};
  win.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape)win.Close();};
  var header=new DockPanel{Background=Brushes.Transparent,Margin=new Thickness(0,0,0,14)};
  DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
  var close=Tool(header,"✕",()=>win.Close());DockPanel.SetDock(close,Dock.Right);
  var title=Txt("UT-TFM   /   任务库",19,Brushes.Cyan);title.FontWeight=FontWeights.Bold;title.Width=185;
  title.MouseLeftButtonDown+=(s,e)=>win.DragMove();header.Children.Add(title);
  var state=Txt("",12,Brushes.Silver);
  var bar=new WrapPanel{Margin=new Thickness(0,0,0,14)};
  DockPanel.SetDock(bar,Dock.Top);root.Children.Add(bar);
  var search=new TextBox{Width=210,Height=34,FontSize=14,Padding=new Thickness(8,0,8,0),VerticalContentAlignment=VerticalAlignment.Center,Background=B("#1b1b1b"),Foreground=Brushes.White,CaretBrush=Brushes.Cyan,BorderBrush=B("#444444"),ToolTip="搜索中英文名称、商人或任务目标"};
  search.Template=SearchSkin("搜索任务、商人或目标");bar.Children.Add(search);
  Func<string[],double,ComboBox> filter=(items,width)=>{
   var box=new ComboBox{ItemsSource=items,SelectedIndex=0,Width=width,Height=34,Margin=new Thickness(8,0,0,0),VerticalContentAlignment=VerticalAlignment.Center};
   box.Template=SelectSkin();box.ItemContainerStyle=ChoiceStyle(typeof(ComboBoxItem));bar.Children.Add(box);return box;
  };
  var merchant=filter(new[]{"全部商人"}.Concat(catalog.tasks.Select(q=>q.trader).Distinct().OrderBy(v=>v)).ToArray(),157);
  var mapChoice=filter(new[]{"全部地图"}.Concat(maps.Select(v=>v.name)).Concat(new[]{"不限地图 / 未列明"}).ToArray(),138);
  var tracking=filter(FromLog?new[]{"日志状态","已接","已完成","未知","失败"}:new[]{"全部状态","追踪中","已完成","未加入"},106);
  var list=new ListBox{Background=B("#171717"),BorderBrush=B("#323232"),Foreground=Brushes.White,FontSize=14,Width=249,Padding=new Thickness(4)};
  ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
  list.Background=Brushes.Transparent;list.BorderThickness=new Thickness(0);list.ItemContainerStyle=ChoiceStyle(typeof(ListBoxItem));
  root.Children.Add(Frame(list,"#171a1d",new Thickness(0,0,12,0)));
  var detail=new StackPanel{Margin=new Thickness(20,17,16,20)};
  var scroll=new ScrollViewer{Content=detail,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};root.Children.Add(Frame(scroll,"#171a1d",new Thickness(0)));
  Func<Quest,int> statusOf=q=>o.goals.Any(g=>g.questId==q.id&&!g.done)?1:o.goals.Any(g=>g.questId==q.id)?2:3;
  Func<Quest,int> filterState=q=>!FromLog?statusOf(q):EventKind(q.id)==10?1:EventKind(q.id)==12?2:EventKind(q.id)==11?4:3;
  Action refresh=null;
  if(nearby!=null){var reset=Tool(bar,"此处 · 查看全部",()=>{nearby=null;refresh();});reset.Click+=(s,e)=>reset.Visibility=Visibility.Collapsed;}
  Action<Quest,ObjectivePin> track=(q,pin)=>{
   var goal=ImportGoal(q,pin);if(goal==null)return;
   goal.done=false;dropping=null;placing=measuring=false;marks.Clear();
   if(goal.map!=o.map)SelectMap(goal.map);
   if(goal.pinned){mainCenter=new Point(goal.x,goal.y);floor=goal.level;o.auto=false;mainZoom=3;Build();}
   Save();RefreshMaps();win.Close();
  };
  Action show=()=>{
   detail.Children.Clear();scroll.ScrollToTop();
   var q=list.SelectedItem as Quest;
   if(q==null){Caption(detail,"没有匹配的任务，请调整搜索条件。");return;}
   var heading=Txt(q.name,21,Brushes.White);heading.FontWeight=FontWeights.Bold;detail.Children.Add(heading);
   detail.Children.Add(Txt(q.en,13,Brushes.Silver));
   Caption(detail,q.trader+"    /    "+(q.level>0?"Lv. "+q.level:"未列等级")+"    /    "+q.xp.ToString("N0")+" XP");
   var areas=String.Join("、",q.maps.Select(MapTitle).Distinct());
   detail.Children.Add(Txt(areas==""?"不限地图 / 未列明":areas,14,Brushes.Cyan));
   if(FromLog)detail.Children.Add(Txt("游戏日志  ·  "+StatusName(EventKind(q.id))+"    /    以下追踪操作只修改手动清单",13,Brushes.Cyan));
   var reqs=catalog.tasks.Where(t=>q.requires.Contains(t.id)).Select(t=>t.name).ToArray();
   if(reqs.Length>0)Caption(detail,"前置关联    "+String.Join("、",reqs));
   if(nearby!=null)foreach(var loc in nearby.Where(x=>x.quest.id==q.id))
    detail.Children.Add(Txt("此处  ·  "+m.name+"  "+FloorTag(loc.level)+"    "+loc.pin.step,14,Brushes.Plum));
   Caption(detail,"目标与需求");
   foreach(string step in q.steps){var row=Txt("◇   "+step,14,Brushes.White);row.Margin=new Thickness(12,9,12,9);detail.Children.Add(Frame(row,"#202429",new Thickness(0,3,0,2)));}
   var actions=Line(detail,2);actions.Margin=new Thickness(0,16,0,7);
   var add=Tool(actions,"加入当前地图 · "+m.name,()=>track(q,null));Active(add,true);
   bool done=statusOf(q)==2;
   Tool(actions,FromLog?(done?"手动清单 · 恢复":"手动清单 · 完成"):done?"恢复追踪":"标记已完成",()=>{
    if(statusOf(q)==3)ImportGoal(q,null);
    foreach(var g in o.goals.Where(x=>x.questId==q.id))g.done=!done;
    Save();RefreshMaps();refresh();
   });
   var pins=q.pins.Where(p=>PinMap(p)>=0).ToArray();
   if(pins.Length==0)Caption(detail,"没有适用的坐标。加入清单后可手动标点。");
   else{
    Caption(detail,"点击目标点，加入追踪并跳转地图 · 楼层按坐标推算");
    foreach(var p in pins.OrderByDescending(pt=>MapKey(pt.map)==m.id)){
     var b=Tool(detail,MapTitle(p.map)+"  "+FloorTag(LevelAt(maps[PinMap(p)],new Spot{x=p.x,y=p.y,z=p.z}))+"   /   "+(Array.IndexOf(q.pins,p)+1)+"    "+p.step,()=>track(q,p));
     b.HorizontalContentAlignment=HorizontalAlignment.Left;b.ToolTip=p.step;
    }
   }
  };
  refresh=()=>{
   string term=search.Text.Trim();var last=list.SelectedItem as Quest;
   var items=catalog.tasks.Where(q=>(nearby==null||nearby.Any(loc=>loc.quest.id==q.id))&&(merchant.SelectedIndex<=0||q.trader==(string)merchant.SelectedItem)
    &&(mapChoice.SelectedIndex<=0||(mapChoice.SelectedIndex>maps.Length?q.maps.Length==0:q.maps.Any(k=>MapKey(k)==maps[mapChoice.SelectedIndex-1].id)))
    &&(tracking.SelectedIndex<=0||tracking.SelectedIndex==filterState(q))
    &&(term==""||(q.name+" "+q.en+" "+q.trader+" "+String.Join(" ",q.steps)).IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0)).ToArray();
   list.ItemsSource=items;list.SelectedItem=items.FirstOrDefault(q=>last!=null?q.id==last.id:nearby!=null?q.id==nearby[0].quest.id:q.id==preferred)??items.FirstOrDefault();
   if(list.SelectedItem!=null)list.ScrollIntoView(list.SelectedItem);
   state.Text="Tarkov.dev   ·   "+catalog.updated+"    "+items.Length+" / "+catalog.tasks.Length+" 条";
   show();
  };
  var update=Tool(header,"检查更新",()=>CheckCatalog(true));
  var logButton=Tool(header,"版本记录",()=>History(win));DockPanel.SetDock(logButton,Dock.Right);
  var metaText=Txt("",12,Brushes.Silver);metaText.Margin=new Thickness(0,0,0,9);DockPanel.SetDock(metaText,Dock.Top);
  root.Children.Insert(1,metaText);
  Action syncView=()=>{
   update.IsEnabled=!downloading;
   update.Content=current.paused?"恢复更新":"检查更新";
   metaText.Text="版本 "+current.hash.Substring(0,8)+"    /    上游检查 "+(current.meta==null?"未知":LocalTime(current.meta.checkedAt))+"    /    数据发布 "+(current.meta==null?catalog.updated:LocalTime(current.meta.published))+"    "+(current.paused?"自动更新已暂停  ":"")+syncStatus;
  };
  catalogChanged=()=>{
   if(!downloading){
    var selected=merchant.SelectedItem as string;
    merchant.ItemsSource=new[]{"全部商人"}.Concat(catalog.tasks.Select(t=>t.trader).Distinct().OrderBy(v=>v)).ToArray();
    merchant.SelectedItem=selected;if(merchant.SelectedIndex<0)merchant.SelectedIndex=0;refresh();
   }
   syncView();
  };
  syncView();
  DockPanel.SetDock(update,Dock.Right);header.Children.Add(state);
  list.SelectionChanged+=(s,e)=>show();search.TextChanged+=(s,e)=>refresh();
  foreach(var box in new[]{merchant,mapChoice,tracking})box.SelectionChanged+=(s,e)=>refresh();
  refresh();
  if(tray==null){
   win.Opacity=0;win.ShowInTaskbar=false;
   win.Loaded+=(sender,args)=>{
    if(nearby!=null){if(list.SelectedItem!=nearby[0].quest||list.Items.Count!=nearby.Select(x=>x.quest.id).Distinct().Count())throw new Exception("quest detail");Console.WriteLine("Map quest detail OK");win.Close();return;}
    search.Text="Debut";if(list.Items.Count==0)throw new Exception("task search");
    search.Text="首秀";if(list.Items.Count==0)throw new Exception("Chinese search");
    search.Clear();mapChoice.SelectedIndex=1;if(list.Items.Count==0)throw new Exception("map filter");
    tracking.SelectedIndex=2;if(list.Items.Count!=0)throw new Exception("task state filter");
    Console.WriteLine("Catalog UI search and filters OK");win.Close();
   };
  }
  win.ShowDialog();
 }

 static ControlTemplate Skin(string type,string body){
  return (ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='"+type+"'>"+body+"</ControlTemplate>");
 }
 static ControlTemplate SearchSkin(string hint){
  return Skin("TextBox",@"<Border Name='box' Background='#101214' CornerRadius='8' BorderBrush='#353a40' BorderThickness='1' Padding='11,0'><Grid><TextBlock Name='hint' Foreground='#92999f' VerticalAlignment='Center' Visibility='Collapsed' Text='"+hint+@"'/><ScrollViewer Name='PART_ContentHost' VerticalAlignment='Center'/></Grid></Border>
   <ControlTemplate.Triggers><Trigger Property='Text' Value=''><Setter TargetName='hint' Property='Visibility' Value='Visible'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='box' Property='BorderBrush' Value='Cyan'/></Trigger></ControlTemplate.Triggers>");
 }
 Border Frame(UIElement content,string color,Thickness margin){
  return new Border{Child=content,Margin=margin,CornerRadius=new CornerRadius(11),Background=B(color),BorderBrush=B("#30353a"),BorderThickness=new Thickness(1)};
 }
 void DarkScroll(FrameworkElement parent){
  var style=new Style(typeof(System.Windows.Controls.Primitives.ScrollBar));
  style.Setters.Add(new Setter(FrameworkElement.WidthProperty,9.0));
  style.Setters.Add(new Setter(Control.TemplateProperty,Skin("ScrollBar",@"<Grid Background='Transparent'><Track Name='PART_Track' Orientation='Vertical' IsDirectionReversed='True'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='#485155' Margin='2' CornerRadius='3'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></Grid>")));
  parent.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)]=style;
 }
 ControlTemplate SelectSkin(){
  return Skin("ComboBox",@"<Grid><ToggleButton Focusable='False' IsChecked='{Binding IsDropDownOpen,Mode=TwoWay,RelativeSource={RelativeSource TemplatedParent}}'><ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border Name='bg' Background='#202428' BorderBrush='#393f44' BorderThickness='1' CornerRadius='8'><TextBlock Text='⌄' Foreground='Cyan' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,10,4'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bg' Property='BorderBrush' Value='Cyan'/></Trigger></ControlTemplate.Triggers></ControlTemplate></ToggleButton.Template></ToggleButton>
   <TextBlock IsHitTestVisible='False' Text='{TemplateBinding SelectionBoxItem}' Foreground='White' TextTrimming='CharacterEllipsis' Margin='11,0,28,0' VerticalAlignment='Center'/>
   <Popup Name='PART_Popup' AllowsTransparency='True' Placement='Bottom' IsOpen='{TemplateBinding IsDropDownOpen}'><Border Background='#1b1f21' BorderBrush='#384044' BorderThickness='1' CornerRadius='9' MinWidth='{Binding ActualWidth,RelativeSource={RelativeSource TemplatedParent}}' Padding='5'><ScrollViewer MaxHeight='315' VerticalScrollBarVisibility='Auto'><ItemsPresenter/></ScrollViewer></Border></Popup></Grid>");
 }
 Style ChoiceStyle(Type type){
  var style=new Style(type);
  style.Setters.Add(new Setter(Control.TemplateProperty,Skin(type.Name,@"<Border Name='bg' Background='Transparent' Margin='1,2' CornerRadius='7' Padding='10,9'><TextBlock Name='txt' Text='{Binding}' Foreground='#e1e6e9' TextWrapping='Wrap'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bg' Property='Background' Value='#293034'/></Trigger><Trigger Property='IsSelected' Value='True'><Setter TargetName='bg' Property='Background' Value='#123739'/><Setter TargetName='txt' Property='Foreground' Value='Cyan'/></Trigger></ControlTemplate.Triggers>")));
  return style;
 }
 Border journal;
 StackPanel cards;
 TextBox findTask;
 TextBlock taskTotal;
 Button pending,finished,expandSteps,trackedOnly;
 bool past,expanded;
 string journalKey;
 Catalog shownCatalog;

 // Only keep explicit quest notifications and profile boundaries; never save raw log content.
 sealed class LogFact {
  public long at,original;public string mode,profile,id;public int kind;
 }
 sealed class LogFeed {
  class Cursor {
   public long offset,stamp,created;public byte[] tail=new byte[0];public List<LogFact> facts=new List<LogFact>();
  }
  readonly Dictionary<string,Cursor> cache=new Dictionary<string,Cursor>(StringComparer.OrdinalIgnoreCase);
  static readonly Regex header=new Regex(@"(?m)^\uFEFF?(\d{4}[-.]\d\d[-.]\d\d \d\d:\d\d:\d\d(?:[.,]\d{1,7})?)(?:\s*([+-]\d\d:\d\d))?\s*\|",RegexOptions.Compiled);
  static readonly Regex context=new Regex(@"Session mode:\s*([\w-]+)|(?:Select(?:ed)?Profile|PrepareSelectedProfileLocally) ProfileId:\s*(\w+)",RegexOptions.IgnoreCase);
  static readonly Regex notice=new Regex(@"ChatMessageReceived|(?:^|\|)(?:push-)?notifications\|.*?new_message",RegexOptions.IgnoreCase);
  static readonly Regex files=new Regex(@"(?:^|[. _-])(?:(?:push-)?notifications|application|output)(?:[._ -].*)?\.log(?:\.\d+)?$",RegexOptions.IgnoreCase);
  static object Field(Dictionary<string,object> obj,string key){object v;return obj!=null&&obj.TryGetValue(key,out v)?v:null;}
  static void Parse(string block,Match h,List<LogFact> facts){
   int end=block.IndexOf('\n');string line=end<0?block:block.Substring(0,end);
   if(line.Length>8192)line=line.Substring(0,8192);
   var c=context.Match(line);var n=notice.Match(line);if(!c.Success&&!n.Success)return;
   DateTimeOffset time;
   string raw=h.Groups[1].Value;
   if(!DateTimeOffset.TryParse(raw.Substring(0,10).Replace('.','-')+raw.Substring(10).Replace(',','.')+" "+h.Groups[2].Value,CultureInfo.InvariantCulture,DateTimeStyles.AllowWhiteSpaces,out time))return;
   long at=time.UtcDateTime.Ticks;
   if(!n.Success){
    if(line.IndexOf("|application|",StringComparison.OrdinalIgnoreCase)<0)return;
    facts.Add(new LogFact{at=at,mode=c.Groups[1].Value,profile=c.Groups[2].Value});return;
   }
   int start=block.IndexOf('{'),last=block.LastIndexOf('}');if(start<0||last<=start||last-start>1048576)return;
   try{
    var root=new JavaScriptSerializer{RecursionLimit=60}.DeserializeObject(block.Substring(start,last-start+1)) as Dictionary<string,object>;
    var msg=Field(root,"message") as Dictionary<string,object>;
    int kind;if(!int.TryParse(Convert.ToString(Field(msg,"type")),out kind)||kind<10||kind>12)return;
    var id=Regex.Match(Convert.ToString(Field(msg,"templateId"))??"",@"^([0-9a-fA-F]{24})(?:\s|$)");
    if(!id.Success)return;
    long dt,original=at;
    if(long.TryParse(Convert.ToString(Field(msg,"dt")),out dt)){
     if(dt>1000000000000L)dt/=1000;
     if(dt>=1400000000L&&dt<4102444800L)original=new DateTime(1970,1,1).AddSeconds(dt).Ticks;
    }
    facts.Add(new LogFact{at=at,original=original,kind=kind,id=id.Groups[1].Value.ToLowerInvariant()});
   }catch(ArgumentException){}catch(InvalidOperationException){}catch(FormatException){}catch(OverflowException){}
  }
  static void ReadMore(string path,Cursor c){
   var info=new FileInfo(path);long stamp=info.LastWriteTimeUtc.Ticks,created=info.CreationTimeUtc.Ticks;
   if(c.created!=created||info.Length<c.offset||(info.Length==c.offset&&stamp!=c.stamp)){
    c.facts.Clear();c.offset=0;c.tail=new byte[0];c.created=created;
   }
   if(info.Length==c.offset)return;
   using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
    stream.Position=c.offset;var buf=new byte[262144];long limit=stream.Length;
    while(stream.Position<limit){
     int read=stream.Read(buf,0,(int)Math.Min(limit-stream.Position,buf.Length));if(read==0)break;
     var bytes=new byte[c.tail.Length+read];Buffer.BlockCopy(c.tail,0,bytes,0,c.tail.Length);Buffer.BlockCopy(buf,0,bytes,c.tail.Length,read);
     // Latin-1 keeps an exact byte-to-character offset for the ASCII log protocol.
     string data=System.Text.Encoding.GetEncoding(28591).GetString(bytes);
     if(c.offset==0&&data.StartsWith("\u00ef\u00bb\u00bf",StringComparison.Ordinal))data="\n\n\n"+data.Substring(3);
     Match h=header.Match(data);int keep=Math.Min(90,bytes.Length);
     while(h.Success){
      Match next=h.NextMatch();int stop=next.Success?next.Index:data.Length;
      if(!next.Success){
       keep=stop-h.Index;
       if(keep>1048576)keep=90;
       break;
      }
      if(stop-h.Index<=1048576)Parse(data.Substring(h.Index,stop-h.Index),h,c.facts);
      h=next;
     }
     c.tail=new byte[keep];Buffer.BlockCopy(bytes,bytes.Length-keep,c.tail,0,keep);c.offset=stream.Position;c.stamp=stamp;
    }
   }
  }
  public int count,errors;
  public Dictionary<string,Dictionary<string,LogFact>> Scan(string folder,long since){
   count=errors=0;
   var result=new Dictionary<string,Dictionary<string,LogFact>>();
   var dirs=new[]{folder}.Concat(Directory.GetDirectories(folder).Where(x=>Path.GetFileName(x).StartsWith("log",StringComparison.OrdinalIgnoreCase)&&(File.GetAttributes(x)&FileAttributes.ReparsePoint)==0));
   foreach(string dir in dirs){
    var all=new List<LogFact>();
    foreach(string path in Directory.GetFiles(dir)){
     if(!files.IsMatch(Path.GetFileName(path)))continue;
     count++;Cursor c;if(!cache.TryGetValue(path,out c))cache[path]=c=new Cursor();
     try{ReadMore(path,c);}catch(IOException){errors++;}catch(UnauthorizedAccessException){errors++;}
     all.AddRange(c.facts);
     var tail=System.Text.Encoding.GetEncoding(28591).GetString(c.tail);var h=header.Match(tail);
     if(h.Success)Parse(tail.Substring(h.Index),h,all);
    }
    string mode="",profile="";
    foreach(var f in all.OrderBy(x=>x.at).ThenBy(x=>x.kind)){
     if(f.kind==0){
      if(f.mode!=""){if(mode!=f.mode)profile="";mode=f.mode;}else profile=f.profile;
      continue;
     }
     if(f.original<since||mode.IndexOf("arena",StringComparison.OrdinalIgnoreCase)>=0)continue;
     string scope=(mode==""?"模式未知":mode)+" / "+(profile==""?"角色未知 · "+Path.GetFileName(dir):profile);
     Dictionary<string,LogFact> bucket;if(!result.TryGetValue(scope,out bucket))result[scope]=bucket=new Dictionary<string,LogFact>();
     LogFact old;if(!bucket.TryGetValue(f.id,out old)||old.original<f.original||(old.original==f.original&&old.kind<f.kind))bucket[f.id]=f;
    }
   }
   return result;
  }
 }
 LogFeed feed=new LogFeed();
 Dictionary<string,Dictionary<string,LogFact>> scopes=new Dictionary<string,Dictionary<string,LogFact>>();
 Dictionary<string,LogFact> observed=new Dictionary<string,LogFact>();
 bool scanning;int generation;
 string logInfo="未连接";
 Button logButton;
 Action updateLogDialog;
 bool FromLog {get{return o.useLog&&!String.IsNullOrEmpty(o.logPath);}}
 int EventKind(string id){LogFact f;return id!=null&&observed.TryGetValue(id,out f)?f.kind:0;}
 static string StatusName(int kind){return kind==10?"已接":kind==11?"失败":kind==12?"已完成":"未知";}
 void SelectScope(string key){
  o.logScope=key;
  if(key==null||!scopes.TryGetValue(key,out observed))observed=new Dictionary<string,LogFact>();
  journalKey=null;RefreshMaps();Save();
 }
 void ResetFeed(){
  generation++;feed=new LogFeed();scopes.Clear();scanning=false;
  logInfo=String.IsNullOrEmpty(o.logPath)?"未连接":"读取中";
  SelectScope(null);if(updateLogDialog!=null)updateLogDialog();ReadFeed();
 }
 void ReadFeed(){
  if(scanning||ending||String.IsNullOrEmpty(o.logPath))return;
  scanning=true;int ticket=generation;var path=o.logPath;long since=o.since;var reader=feed;
  System.Threading.ThreadPool.QueueUserWorkItem(delegate{
   Dictionary<string,Dictionary<string,LogFact>> result=null;string info;
   try{
    result=reader.Scan(path,since);
    info=reader.count==0?"未发现日志文件":reader.count+" 文件 · "+DateTime.Now.ToString("HH:mm:ss")+(reader.errors>0?" · 读取异常 "+reader.errors:"");
   }catch(Exception){info="日志读取失败，请检查目录权限";}
   if(Dispatcher.HasShutdownStarted)return;
   Dispatcher.BeginInvoke(new Action(()=>{
    if(ticket!=generation||ending)return;scanning=false;logInfo=info;
    if(result!=null){
     scopes=result;
     string key=o.logScope;
     if(String.IsNullOrEmpty(key)&&scopes.Count==1)key=scopes.Keys.First();
     Dictionary<string,LogFact> next;
     if(key==null||!scopes.TryGetValue(key,out next))next=new Dictionary<string,LogFact>();
     if(key!=o.logScope||next.Count!=observed.Count||next.Any(p=>EventKind(p.Key)!=p.Value.kind||observed[p.Key].original!=p.Value.original)){
      SelectScope(key);if(catalogChanged!=null)catalogChanged();
     }
    }
    if(updateLogDialog!=null)updateLogDialog();
    UpdateLogButton();
   }));
  });
 }
 void UpdateLogButton(){
  if(logButton==null)return;
  logButton.Content=String.IsNullOrEmpty(o.logPath)?"连接游戏日志  ›":FromLog?"日志  ·  "+(observed.Count==0?"选择角色 / 检查":observed.Count+" 条任务")+"  ›":"手动清单  ·  日志设置  ›";
  logButton.ToolTip=logInfo+"  "+o.logScope;
 }
 List<Goal> LogGoals(){
  var list=new List<Goal>();
  foreach(var q in catalog.tasks){
   int state=EventKind(q.id);if(state!=10&&state!=12)continue;
   var pins=TaskLocations().Where(x=>x.quest==q).ToArray();
   if(pins.Length==0&&q.maps.Any(k=>MapKey(k)==m.id))list.Add(new Goal{map=o.map,questId=q.id,name=q.name,done=state==12});
   foreach(var loc in pins)list.Add(new Goal{map=o.map,questId=q.id,name=q.name,done=state==12,pinned=true,x=loc.uv.X,y=loc.uv.Y,level=loc.level});
  }
  return list;
 }
 void LogsWindow(){
  var root=new DockPanel{Margin=new Thickness(18)};DarkScroll(root);
  var win=new Window{Owner=host,Title="UT-TFM · 本地任务日志",Width=Math.Min(680,SystemParameters.WorkArea.Width),Height=Math.Min(680,SystemParameters.WorkArea.Height),WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,Content=Frame(root,"#101416",new Thickness(0)),WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=host.FontFamily};
  var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
  var title=new DockPanel();top.Children.Add(title);
  var close=Tool(title,"✕",()=>win.Close());DockPanel.SetDock(close,Dock.Right);
  var label=Txt("UT-TFM   /   本地任务日志",18,Brushes.Cyan);label.MouseLeftButtonDown+=(s,e)=>win.DragMove();title.Children.Add(label);
  Caption(top,"选择游戏安装目录下的 Logs 或单次运行目录。只在本机读取，每 5 秒检查。\n记录不全时无法还原全部进度。请按角色和开档日期筛选，避免混入旧档。");
  var controls=Line(top,4);
  Tool(controls,"选择目录",()=>{using(var dlg=new F.FolderBrowserDialog{Description="选择 EFT 游戏的 Logs 文件夹",ShowNewFolderButton=false}){
   if(dlg.ShowDialog()!=F.DialogResult.OK)return;
   var sub=Path.Combine(dlg.SelectedPath,"Logs");o.logPath=Directory.Exists(sub)?sub:dlg.SelectedPath;o.useLog=true;ResetFeed();
  }});
  Tool(controls,"重新扫描",()=>{generation++;scanning=false;feed=new LogFeed();ReadFeed();});
  Button source=null;source=Tool(controls,"",()=>{o.useLog=!o.useLog;SelectScope(o.logScope);updateLogDialog();});
  Tool(controls,"断开并清除",()=>{o.logPath=null;o.useLog=false;o.since=0;ResetFeed();});
  var state=Txt("",12,Brushes.Silver);state.Margin=new Thickness(2,8,2,8);top.Children.Add(state);
  var filters=new DockPanel();top.Children.Add(filters);
  var date=new TextBox{Width=114,Height=34,Foreground=Brushes.White,CaretBrush=Brushes.Cyan,Template=SearchSkin("yyyy-MM-dd"),Text=o.since==0?"":new DateTime(o.since,DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd")};
  var apply=Tool(filters,"应用开档日期",()=>{
   DateTime from;
   if(date.Text.Trim()=="")o.since=0;
   else if(DateTime.TryParseExact(date.Text.Trim(),"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out from))o.since=from.ToUniversalTime().Ticks;
   else{MessageBox.Show(win,"请输入 yyyy-MM-dd 格式的日期，留空表示不限。");return;}
   ResetFeed();
  });DockPanel.SetDock(apply,Dock.Right);DockPanel.SetDock(date,Dock.Right);filters.Children.Add(date);
  var choice=new ComboBox{Height=34,Template=SelectSkin(),ItemContainerStyle=ChoiceStyle(typeof(ComboBoxItem)),Margin=new Thickness(0,0,8,0)};filters.Children.Add(choice);
  var stats=Txt("",14,Brushes.Cyan);stats.Margin=new Thickness(2,12,2,10);top.Children.Add(stats);
  var modes=new DockPanel();top.Children.Add(modes);
  var kind=new ComboBox{ItemsSource=new[]{"全部记录","已接","失败","已完成"},SelectedIndex=0,Width=118,Height=34,Template=SelectSkin(),ItemContainerStyle=ChoiceStyle(typeof(ComboBoxItem))};modes.Children.Add(kind);
  var term=new TextBox{Template=SearchSkin("搜索任务、商人或 ID"),Foreground=Brushes.White,CaretBrush=Brushes.Cyan,Height=34,Margin=new Thickness(8,0,0,0)};modes.Children.Add(term);
  var rows=new StackPanel{Margin=new Thickness(0,10,4,0)};root.Children.Add(new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
  bool changing=false;string last=null;
  Action render=()=>{
   rows.Children.Clear();
   foreach(var fact in observed.Values.OrderByDescending(f=>f.original)){
    if(kind.SelectedIndex>0&&kind.SelectedIndex+9!=fact.kind)continue;
    var q=catalog.tasks.FirstOrDefault(x=>x.id==fact.id);
    string name=q==null?"未收录 · "+fact.id:q.name+"   /   "+q.trader;
    if((name+" "+fact.id+" "+(q==null?"":q.en)).IndexOf(term.Text.Trim(),StringComparison.OrdinalIgnoreCase)<0)continue;
    var line=new DockPanel();rows.Children.Add(line);
    if(q!=null){var link=Tool(line,"详情",()=>{win.Close();OpenCatalogFor(null,q.id);});DockPanel.SetDock(link,Dock.Right);}
    var flag=Txt(StatusName(fact.kind),13,fact.kind==11?Brushes.Salmon:fact.kind==12?Brushes.LightGreen:Brushes.Cyan);flag.Width=54;line.Children.Add(flag);
    var nameText=Txt(name,13,Brushes.White);nameText.ToolTip=new DateTime(fact.original,DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");line.Children.Add(nameText);
   }
   if(rows.Children.Count==0)Caption(rows,"暂无匹配记录。未出现的任务状态未知。");
  };
  updateLogDialog=()=>{
   state.Text=(o.logPath??"未选择目录")+"   ·   "+logInfo;
   source.IsEnabled=!String.IsNullOrEmpty(o.logPath);source.Content=FromLog?"切回手动清单":"使用日志清单";
   if(o.since==0&&String.IsNullOrEmpty(o.logPath))date.Clear();
   var names=new[]{"请选择模式 / 角色"}.Concat(scopes.Keys.OrderBy(x=>x)).ToArray();
   var key=String.Join("|",names)+"|"+o.logScope+"|"+String.Join(",",observed.Values.Select(x=>x.id+x.original+"-"+x.kind));
   if(last==key)return;last=key;
   changing=true;choice.ItemsSource=names;choice.SelectedIndex=Math.Max(0,Array.IndexOf(names,o.logScope));changing=false;
   stats.Text="已接  "+observed.Values.Count(f=>f.kind==10)+"     已完成  "+observed.Values.Count(f=>f.kind==12)+"     失败  "+observed.Values.Count(f=>f.kind==11)+"     ·     仅统计最后一次明确通知";
   render();
  };
  choice.SelectionChanged+=(s,e)=>{if(!changing&&choice.SelectedIndex>0){SelectScope((string)choice.SelectedItem);updateLogDialog();}};
  term.TextChanged+=(s,e)=>render();kind.SelectionChanged+=(s,e)=>render();
  win.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape)win.Close();};
  win.Closed+=(s,e)=>updateLogDialog=null;
  updateLogDialog();ReadFeed();
  if(tray==null){win.Opacity=0;win.Loaded+=(s,e)=>win.Close();}
  win.ShowDialog();
 }
 void TestLogs(){
  var dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"ut-log-"+Guid.NewGuid().ToString("N"))).FullName;
  var app=Path.Combine(dir,"game application.log");var path=Path.Combine(dir,"game push-notifications.log");
  try{
   var log=new LogFeed();var q=catalog.tasks.First(t=>t.pins.Any(p=>PinMap(p)>=0));var id=q.id;
   string prefix="2026-12-31 10:00:0";
   File.WriteAllText(app,prefix+"0.000 +03:00|ver|Info|application|Session mode: Pve\n"+prefix+"1.000 +03:00|ver|Info|application|SelectProfile ProfileId:abc AccountId:123\n");
   Func<int,int,string> ev=(t,k)=>prefix+t+".000 +03:00|ver|Info|push-notifications|Got notification | ChatMessageReceived\n{\n\"message\":{\"type\":"+k+",\"templateId\":\""+id+" text\"}}\n";
   File.WriteAllText(path,ev(2,10)+ev(3,4)+ev(4,11).TrimEnd().TrimEnd('}'));
   if(log.Scan(dir,0)["Pve / abc"][id].kind!=10)throw new Exception("log accept");
   File.AppendAllText(path,"}}\n");if(log.Scan(dir,0)["Pve / abc"][id].kind!=11)throw new Exception("log fail");
   File.AppendAllText(path,ev(5,10)+ev(6,12)+ev(2,10));
   var data=log.Scan(dir,0);if(data["Pve / abc"][id].kind!=12||log.Scan(dir,DateTime.MaxValue.Ticks).Count!=0)throw new Exception("log replay");
   File.AppendAllText(app,prefix+"7.000 +03:00|ver|Info|application|Session mode: Regular\n");
   File.AppendAllText(path,ev(8,10));if(log.Scan(dir,0).Count!=2)throw new Exception("log scope");
   scopes=data;SelectScope("Pve / abc");LogsWindow();SelectScope(null);scopes.Clear();
   Console.WriteLine("Log scan, partial write, failure, restart, replay, scope and UI OK");
  }finally{File.Delete(path);File.Delete(app);Directory.Delete(dir);}
 }
 void CreateJournal(DockPanel layout){
  var body=new DockPanel{Margin=new Thickness(14,16,12,10)};
  journal=new Border{Width=286,Background=B("#121416"),BorderBrush=B("#2b3033"),BorderThickness=new Thickness(1,0,0,0),Child=body};
  DockPanel.SetDock(journal,Dock.Right);layout.Children.Add(journal);
  var head=new StackPanel();DockPanel.SetDock(head,Dock.Top);body.Children.Add(head);
  var title=new DockPanel();head.Children.Add(title);
  var close=Tool(title,"›",()=>o.hideJournal=true);DockPanel.SetDock(close,Dock.Right);close.ToolTip="收起任务栏";
  taskTotal=Txt("",17,Brushes.White);taskTotal.FontWeight=FontWeights.Bold;title.Children.Add(taskTotal);
  logButton=Tool(head,"连接游戏日志",LogsWindow);logButton.Margin=new Thickness(0,5,0,9);
  var modes=Line(head,2);
  pending=Tool(modes,"已接任务",()=>past=false);finished=Tool(modes,"已完成",()=>past=true);
  findTask=new TextBox{Height=36,Margin=new Thickness(1,10,1,8),FontSize=13,VerticalContentAlignment=VerticalAlignment.Center,Foreground=Brushes.White,CaretBrush=Brushes.Cyan};
  findTask.Template=SearchSkin("搜索当前地图任务或商人");head.Children.Add(findTask);
  findTask.TextChanged+=(s,e)=>RefreshJournal();
  var opts=Line(head,2);
  expandSteps=Tool(opts,"目标详情",()=>expanded=!expanded);
  trackedOnly=Tool(opts,"仅标已接",()=>o.trackedMap=!o.trackedMap);
  trackedOnly.ToolTip="地图只显示已加入本地清单且未完成的任务地点";
  var foot=Line(body,2);DockPanel.SetDock(foot,Dock.Bottom);foot.Margin=new Thickness(0,10,0,0);
  Active(Tool(foot,"＋  任务库",OpenCatalog),true);
  Button edit=null;edit=Tool(foot,"管理清单",()=>OpenPanel(edit,3));
  cards=new StackPanel{Margin=new Thickness(0,8,4,0)};
  var sc=new ScrollViewer{Content=cards,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  DarkScroll(sc);body.Children.Add(sc);
 }
 void RefreshJournal(){
  if(journal==null)return;
  journal.Visibility=o.hideJournal?Visibility.Collapsed:Visibility.Visible;
  UpdateLogButton();var local=FromLog?LogGoals():LocalGoals().ToList();
  var groups=local.GroupBy(t=>String.IsNullOrEmpty(t.questId)?"manual"+local.IndexOf(t):t.questId).ToList();
  int active=groups.Count(g=>g.Any(t=>!t.done));
  goalsButton.Content=dropping==null?(o.hideJournal?"‹  已接 ":"任务 ")+active:"点击目标 · Esc 取消";
  Active(goalsButton,dropping!=null||!o.hideJournal);
  if(o.hideJournal)return;
  string term=findTask.Text.Trim();
  var key=o.map+"|"+FromLog+"|"+past+"|"+expanded+"|"+o.trackedMap+"|"+term+"|"+json.Serialize(local);
  if(shownCatalog==catalog&&key==journalKey)return;
  journalKey=key;shownCatalog=catalog;
  taskTotal.Text=m.name+(FromLog?"   /   日志":"   /   手动");
  pending.Content="已接任务  "+active;finished.Content="已完成  "+(groups.Count-active);
  Active(pending,!past);Active(finished,past);Active(expandSteps,expanded);Active(trackedOnly,o.trackedMap);
  cards.Children.Clear();
  foreach(var group in groups.Where(g=>g.All(t=>t.done)==past)){
   var quest=catalog.tasks.FirstOrDefault(t=>t.id==group.Key);
   var goal=group.First(t=>t.done==past);
   var name=quest==null?goal.name:quest.name;
   if((name+" "+(quest==null?"":quest.trader+" "+quest.en)).IndexOf(term,StringComparison.OrdinalIgnoreCase)<0)continue;
   var cardBody=new StackPanel{Margin=new Thickness(12)};
   cards.Children.Add(Frame(cardBody,"#1b1e21",new Thickness(0,3,0,6)));
   var title=Txt((past?"✓  ":"◆  ")+name,15,past?Brushes.Silver:Brushes.White);title.FontWeight=FontWeights.SemiBold;cardBody.Children.Add(title);
   var targets=group.Where(t=>t.pinned&&t.done==past).ToList();
   var desc=Txt((quest==null?"自定义":quest.trader)+"   ·   "+(targets.Count==0?(FromLog?"无固定坐标":"待标点"):String.Join(" / ",targets.Select(t=>FloorTag(t.level)).Distinct())),12,Brushes.Cyan);
   desc.Margin=new Thickness(0,5,0,7);cardBody.Children.Add(desc);
   if(expanded&&quest!=null)foreach(var step in quest.steps)Caption(cardBody,"·  "+step);
   foreach(var pin in targets){
    var jump=Tool(cardBody,"⌖  "+FloorTag(pin.level)+"    定位目标 "+(targets.IndexOf(pin)+1),()=>{
     dropping=null;placing=measuring=false;marks.Clear();floor=pin.level;o.auto=false;mainCenter=new Point(pin.x,pin.y);mainZoom=3;Build();
    });jump.HorizontalContentAlignment=HorizontalAlignment.Left;
   }
   if(!FromLog&&!past&&targets.Count==0)Tool(cardBody,"＋  在地图上标点",()=>{placing=measuring=false;marks.Clear();dropping=goal;Keyboard.ClearFocus();});
   var actions=Line(cardBody,FromLog||quest==null?1:2);actions.Margin=new Thickness(0,5,0,0);
   if(quest!=null)Tool(actions,"任务详情",()=>OpenCatalogFor(null,quest.id));
   if(!FromLog)Tool(actions,past?"恢复追踪":"完成任务",()=>{foreach(var t in group){t.done=!past;if(dropping==t)dropping=null;}});
  }
  if(cards.Children.Count==0){
   var empty=Txt(term!=""?"没有匹配的任务":FromLog?"此地图暂无对应日志任务。\n点击上方日志按钮查看全部记录。":past?"当前地图暂无已完成任务":"还没有追踪任务\n从任务库选择任务，加入当前地图。",13,Brushes.Silver);
   empty.Margin=new Thickness(12,24,12,24);empty.TextAlignment=TextAlignment.Center;
   cards.Children.Add(Frame(empty,"#191c1e",new Thickness(0,5,0,0)));
  }
 }
 void TaskPage(Panel body){
  ControlButton(body,"打开任务库   ·   "+catalog.tasks.Length+" 条",OpenCatalog,true);
  var local=LocalGoals().ToArray();
  Caption(body,m.name+"  /  本地任务     "+local.Count(g=>g.done)+" / "+local.Length+" 已完成");
  Caption(body,"输入任务名，按 Enter 添加。进度需手动勾选。");
  var entry=new TextBox{Height=35,FontSize=14,MaxLength=40,Background=B("#101010"),Foreground=Brushes.White,CaretBrush=Brushes.Cyan,BorderBrush=B("#404040"),Padding=new Thickness(7,0,7,0),VerticalContentAlignment=VerticalAlignment.Center};
  body.Children.Add(entry);
  Action add=()=>{
   string name=entry.Text.Trim();if(name.Length==0){entry.Focus();return;}
   o.goals.Add(new Goal{map=o.map,name=name,level=floor});Save();RefreshMaps();PanelBody();
  };
  entry.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;add();}};
  var create=new Button{Template=toggleButton.Template,Content="＋  添加任务",Height=34,Margin=new Thickness(2,6,2,2),Cursor=Cursors.Hand};
  Active(create,true);create.Click+=(s,e)=>add();body.Children.Add(create);
  Caption(body,"标点后在主地图点击目标。切换楼层可查看对应目标。");
  foreach(var goal in local.OrderBy(g=>g.done)){
   var pos=new Point(goal.x,goal.y);
   var dist=goal.pinned&&located?"   "+(pos-player).Length.ToString("0")+" m":"";
   Caption(body,(goal.done?"✓  ":"◇  ")+goal.name+(goal.pinned?"   ·   "+(goal.level<0?"B1":goal.level+"F")+dist:""));
   var actions=Line(body,goal.done?2:goal.pinned?3:2);
   ControlButton(actions,goal.done?"恢复":"完成",()=>{goal.done=!goal.done;if(goal==dropping)dropping=null;},goal.done);
   if(goal.done)ControlButton(actions,"删除",()=>o.goals.Remove(goal));
   else{
    ControlButton(actions,goal.pinned?"改位置":"标点",()=>{Dismiss();Restore();placing=measuring=false;marks.Clear();dropping=goal;Keyboard.ClearFocus();});
    if(goal.pinned)ControlButton(actions,"查看",()=>{Dismiss();Restore();floor=goal.level;o.auto=false;mainCenter=pos;mainZoom=3;Build();});
   }
  }
 }

 public class RiskMap {public string id;public Spot[] points;}
 // Each named spawn group gets one oriented envelope, padded six game metres.
 static Spot SpawnBlock(Spot[] group,int number){
  Vector axis=new Vector(1,0);double longest=0;
  foreach(var a in group)foreach(var b in group){
   var diff=new Vector(b.x-a.x,b.z-a.z);
   if(diff.LengthSquared>longest){longest=diff.LengthSquared;axis=diff;}
  }
  axis.Normalize();var cross=new Vector(-axis.Y,axis.X);
  var along=group.Select(p=>p.x*axis.X+p.z*axis.Y).ToArray();
  var across=group.Select(p=>p.x*cross.X+p.z*cross.Y).ToArray();
  double l=along.Min()-6,r=along.Max()+6,t=across.Min()-6,bottom=across.Max()+6;
  var mid=axis*((l+r)/2)+cross*((t+bottom)/2);
  var corners=new[]{axis*l+cross*t,axis*r+cross*t,axis*r+cross*bottom,axis*l+cross*bottom};
  return new Spot{k="marksman",zone=group[0].zone,x=mid.X,z=mid.Y,y=group.Average(p=>p.y),
   t="狙击 SCAV 参考区 "+number+" · "+group.Length+" 个候选点",
   outline=corners.Select(v=>new[]{v.X,v.Y}).ToArray()};
 }
 static void ReadRisks(){
  foreach(var data in json.Deserialize<RiskMap[]>(Read("hazards.json"))){
   var map=maps.First(t=>t.id==data.id);
   var blocks=data.points.Where(p=>p.k=="marksman").GroupBy(p=>p.zone).Select((g,i)=>SpawnBlock(g.ToArray(),i+1));
   data.points=data.points.Where(p=>p.k!="marksman").Concat(blocks).ToArray();
   map.risks=new[]{new GeometryGroup{FillRule=FillRule.Nonzero},new GeometryGroup{FillRule=FillRule.Nonzero},new GeometryGroup{FillRule=FillRule.Nonzero}};
   foreach(var point in data.points){
    if(point.outline==null)continue;
    var shape=new StreamGeometry{FillRule=FillRule.Nonzero};
    using(var path=shape.Open()){
     for(int n=0;n<point.outline.Length;n++){
      var v=point.outline[n];var xy=map.XY(new Spot{x=v[0],z=v[1]});
      if(n==0)path.BeginFigure(xy,true,true);else path.LineTo(xy,true,false);
     }
    }
    shape.Freeze();point.area=shape;map.risks[point.k=="mine"?0:point.k=="boundary"?1:2].Children.Add(shape);
   }
   foreach(var group in map.risks)group.Freeze();
   map.points=map.points.Concat(data.points).ToArray();
  }
 }
 static readonly Brush mineInk=new SolidColorBrush(Color.FromArgb(84,255,29,40));
 static readonly Brush boundaryInk=new SolidColorBrush(Color.FromArgb(61,255,144,12));
 static Brush RiskColor(int index){if(index==12)return Brushes.Plum;if(index==11)return stepInk;return index==8?Brushes.Tomato:index==9?Brushes.Orange:Brushes.Gold;}
 static readonly Brush scavInk=new SolidColorBrush(Color.FromArgb(92,255,222,25));
 void DrawRiskAreas(DrawingContext dc,double ratio,Spot selected){
  if(floor!=1||ratio<=0)return;
  dc.PushClip(new RectangleGeometry(new Rect(0,0,m.W,m.H)));
  for(int index=8;index<=10;index++){
   if(!Enabled(index))continue;
   double pulse=Math.Max(0,until[index]-clock.ElapsedMilliseconds);
   var edge=new Pen(RiskColor(index),(1.35+(pulse>0?1.2*(1-Math.Cos(pulse*Math.PI/250)):0))/ratio);
   if(index==9)edge.DashStyle=DashStyles.Dash;
   dc.DrawGeometry(index==8?mineInk:index==9?boundaryInk:scavInk,edge,m.risks[index-8]);
  }
  if(selected!=null&&selected.area!=null&&Enabled(Array.IndexOf(keys,selected.k))){
   dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(45,0,255,255)),new Pen(Brushes.Cyan,2.2/ratio),selected.area);
  }
  dc.Pop();
 }
  Matrix mainViewMatrix,miniViewMatrix;
 Point mainAreaPin,miniAreaPin;
 static string FloorTag(int n){return n<0?"B"+(-n):n+"F";}
 sealed class TaskMarker {public Quest quest;public ObjectivePin pin;public Point uv;public int level;}
 sealed class TaskGroup {public Point at;public Rect box;public List<TaskMarker> entries=new List<TaskMarker>();}
 readonly List<TaskGroup> mainTasks=new List<TaskGroup>(),miniTasks=new List<TaskGroup>();
 readonly List<TaskMarker> locations=new List<TaskMarker>();
 readonly Dictionary<string,FormattedText> badges=new Dictionary<string,FormattedText>();
 Catalog indexedCatalog;Map indexedMap;
 List<TaskMarker> TaskLocations(){
  if(indexedCatalog==catalog&&indexedMap==m)return locations;
  indexedCatalog=catalog;indexedMap=m;locations.Clear();
  foreach(var q in catalog.tasks)foreach(var pin in q.pins){
   if(PinMap(pin)!=o.map)continue;
   var p=new Spot{x=pin.x,y=pin.y,z=pin.z};var uv=m.XY(p);int level=GetFloor(p);
   if(locations.Any(a=>a.quest==q&&a.pin.step==pin.step&&a.level==level&&(a.uv-uv).LengthSquared<1))continue;
   locations.Add(new TaskMarker{quest=q,pin=pin,uv=uv,level=level});
  }
  return locations;
 }
 void DrawTasks(DrawingContext d,Matrix view,double w,double h,bool main){
  var groups=main?mainTasks:miniTasks;groups.Clear();var a=o.look;if(!o.showTasks||(!main&&!a.mini))return;
  var ink=inks[a.tint];
  foreach(var loc in TaskLocations().OrderByDescending(t=>t.level==floor)){
   if(o.trackedMap&&(FromLog?EventKind(loc.quest.id)!=10:!LocalGoals().Any(t=>t.questId==loc.quest.id&&!t.done)))continue;
   if(a.onlyFloor&&loc.level!=floor)continue;
   if(a.hideDone&&(FromLog?EventKind(loc.quest.id)==12:o.goals.Any(t=>t.questId==loc.quest.id&&t.done)&&!o.goals.Any(t=>t.questId==loc.quest.id&&!t.done)))continue;
   var at=view.Transform(loc.uv);if(at.X<0||at.X>w||at.Y<0||at.Y>h)continue;
   var group=groups.FirstOrDefault(g=>Math.Abs(g.at.X-at.X)<=a.spacing&&Math.Abs(g.at.Y-at.Y)<a.badge+11);
   if(group==null){group=new TaskGroup{at=at};groups.Add(group);}
   group.entries.Add(loc);
  }
  double pulse=Math.Max(0,until[12]-clock.ElapsedMilliseconds);
  var edge=new Pen(ink,1+(pulse>0?1-Math.Cos(pulse*Math.PI/250):0));
  var bg=B("#ec201825");
  foreach(var group in groups){
   var at=group.at;int level=group.entries[0].level;
   int count=group.entries.Select(t=>t.quest.id).Distinct().Count();
   string label=FloorTag(level)+(group.entries.Any(t=>t.level!=level)?"↕":"")+(count>1?" ×"+count:"");
   FormattedText msg;
   if(!badges.TryGetValue(label,out msg))badges[label]=msg=new FormattedText(label,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI Semibold"),a.badge,Brushes.White,1);
   double width=msg.Width+10;
   double bh=msg.Height+4;var box=new Rect(Math.Max(0,Math.Min(w-width,at.X-width/2)),at.Y<bh+9?at.Y+7:at.Y-bh-8,width,bh);
   group.box=box;
   d.PushOpacity(level==floor||pulse>0?1:a.fade/100.0);
   d.DrawLine(edge,at,new Point(at.X,box.Y+9));
   d.DrawEllipse(ink,new Pen(Brushes.Black,1),at,4,4);
   d.DrawRoundedRectangle(bg,edge,box,4,4);
   d.DrawText(msg,new Point(box.X+5,box.Y+2));d.Pop();
  }
 }
 void DrawGoals(DrawingContext d,Matrix view,bool main){
  foreach(var g in LocalGoals().Where(t=>t.pinned&&!t.done&&t.level==floor)){
   var p=new Point(g.x,g.y);var q=view.Transform(p);
   d.PushTransform(new TranslateTransform(q.X,q.Y));
   d.DrawGeometry(Brushes.Black,new Pen(Brushes.Cyan,2),Geometry.Parse("M0 -9 L9 0 0 9 -9 0 Z"));
   d.DrawEllipse(Brushes.Cyan,null,new Point(),2,2);d.Pop();
   var name=g.name.Length>12?g.name.Substring(0,12)+"…":g.name;
   var msg=(main||!located?name:"")+(located?" "+(p-player).Length.ToString("0")+" m":"");
   var text=new FormattedText(msg,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Microsoft YaHei UI"),12,Brushes.Cyan,1);
   d.DrawRoundedRectangle(B("#df111111"),null,new Rect(q.X+11,q.Y-10,text.Width+8,20),3,3);
   d.DrawText(text,new Point(q.X+15,q.Y-text.Height/2));
  }
 }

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
 {"land","#405749"},{"trees","#293f34"},{"building","#202827"},{"floor","#919488"},{"locked","#c18b47"},{"stairs","#7d9096"},{"cement","#69706e"},{"rock","#888878"},{"water","#397797"},{"wood","#705843"},{"tarmac","#666c66"},{"gravel","#807560"},{"danger","#88e17761"}};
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
 largeTiles=smallTiles=null;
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
 Paint(d,ActualWidth,ActualHeight);Trim(d,ActualWidth,ActualHeight);} void Paint(DrawingContext d,double w,double h,bool main=false){
 var mid=new Point(w/2,h/2);
 Geometry mask=!main&&o.round?(Geometry)new EllipseGeometry(mid,w/2,h/2):new RectangleGeometry(new Rect(0,0,w,h));
 d.PushClip(mask);
 d.DrawGeometry(main?Brushes.Transparent:new SolidColorBrush(Color.FromArgb((byte)Math.Max(1,o.shade*2.55),12,12,12)),null,mask);
 double rotation=Angle(),rad=rotation*Math.PI/180,co=Math.Abs(Math.Cos(rad)),si=Math.Abs(Math.Sin(rad));
 double fit=Math.Min(w/(co*m.W+si*m.H),h/(si*m.W+co*m.H));
 if(o.mode==2&&located)fit=Math.Min(w/m.W,h/m.H);
 double scale=fit*(main ? .92*mainZoom:(located||!o.follow?o.zoom:1));
 Point center=main?mainCenter:this.center;if(main)mainScale=scale;else this.scale=scale;
 var view=new Matrix(scale,0,0,scale,mid.X-center.X*scale,mid.Y-center.Y*scale);
 view.RotateAt(rotation,mid.X,mid.Y);
 d.PushTransform(new MatrixTransform(view));d.DrawDrawing(scene);if(o.satellite)DrawSatellite(d,view,w,h,scale,main);DrawRiskAreas(d,scale,main?mainTip:miniTip);d.Pop();
 if(main)mainViewMatrix=view;else miniViewMatrix=view;
 var hits=main?mainHits:miniHits;hits.Clear();
 var taken=new List<Rect>();
 foreach(var p in m.points){
 if(p.area!=null||p.k=="stairs")continue;
 var uv=m.XY(p);Point q=view.Transform(uv);
 if(q.Y< -32||q.Y>h+32||q.X< -128||q.X>w+128)continue;
 int k=Array.IndexOf(keys,p.k);if(k>0&&Enabled(k)&&(main||k==1)){
  if(main)Mark(d,q,k,p==focus);else d.DrawEllipse(Brushes.Cyan,new Pen(Brushes.Black,1.5),q,4,4);
  hits.Add(new Hit(p,new Rect(q.X-12,q.Y-12,24,24),q));
 }
 if(o.names&&p.k=="label"&&(main||p.rank<16)){
 FormattedText label;if(!captions.TryGetValue(p,out label))captions[p]=label=new FormattedText(p.t,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Microsoft YaHei UI"),o.look.place,Brushes.White,1.0);
 var r=new Rect(q.X-label.Width/2-3,q.Y-label.Height/2-1,label.Width+6,label.Height+2);
 if(taken.Any(a=>a.IntersectsWith(r)))continue;taken.Add(r);hits.Add(new Hit(p,r,q));
 d.DrawRoundedRectangle(labelShade,null,r,3,3);d.DrawText(label,new Point(r.X+3,r.Y+1));}}
 DrawSteps(d,view,w,h,main,hits);
 DrawTasks(d,view,w,h,main);
 DrawGoals(d,view,main);
 if(located){
 var q=view.Transform(player);
 d.PushTransform(new TranslateTransform(q.X,q.Y));d.PushTransform(new RotateTransform(yaw+rotation));
 // Use a separate alpha gradient because B() normalizes cyan to an opaque UI accent.
 if(o.pov>0){
  var cone=new LinearGradientBrush(Color.FromArgb((byte)Math.Round(255.0*Limit(o.pov,0,100)/100),0,255,255),Color.FromArgb(0,0,255,255),new Point(.5,1),new Point(.5,0));
  d.DrawGeometry(cone,null,Geometry.Parse("M0 0L-24 -46 Q0 -58 24 -46Z"));
 }
 d.DrawGeometry(Brushes.Cyan,new Pen(Brushes.White,1.6),Geometry.Parse("M0 -12L-8 8L0 5L8 8Z"));d.Pop();d.Pop();}
 if(main&&scale>0){
   var pen=new Pen(Brushes.Cyan,2);
   double meters=Math.Pow(10,Math.Floor(Math.Log10(125/scale)));
   if(meters*scale<25)meters*=5;else if(meters*scale<60)meters*=2;
   d.DrawLine(new Pen(Brushes.White,1),new Point(18,h-12),new Point(18+meters*scale,h-12));
   string caption=meters+" m";
   if(measuring){
    var pts=marks.Select(p=>view.Transform(p)).ToArray();
    foreach(var pt in pts)d.DrawEllipse(Brushes.Black,pen,pt,4,4);
    if(pts.Length==2)d.DrawLine(pen,pts[0],pts[1]);
    caption=pts.Length==2?(marks[1]-marks[0]).Length.ToString("F1")+" m":pts.Length==1?"点击终点":"点击起点";
   }
   d.DrawText(new FormattedText(caption,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Microsoft YaHei UI"),13,measuring?Brushes.Cyan:Brushes.White,1),new Point(18,h-33));
  }
 PinEffects(d,hits,main?mainTip:miniTip,w,h,!main&&o.round);
 d.Pop();}
 static double Num(object v){return Convert.ToDouble(v);}
 static bool Between(double v,object a,object b){return v>=Math.Min(Num(a),Num(b))&&v<=Math.Max(Num(a),Num(b));}
 int GetFloor(Spot p){return LevelAt(m,p);}
 static int LevelAt(Map area,Spot p){
 int best=1;double score=double.MinValue;
 foreach(var f in area.floors)foreach(var r in f.regions??new object[0][]){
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
 void SelectMap(int i){mainTip=miniTip=null;Array.Clear(until,0,until.Length);pulses.Stop();dropping=null;focus=null;placing=measuring=false;marks.Clear();o.map=i;m=maps[i];mainZoom=1;mainCenter=center=new Point(m.W/2,m.H/2);floor=1;located=false;Build();}

 static int Limit(int n,int low,int high){return Math.Min(high,Math.Max(low,n));}
 void SetSize(int w,int h){
  if(o.round)o.diameter=Limit(w,160,2160);
  else{o.w=Limit(w,160,3840);o.h=Limit(h,120,2160);}
  Resize();
 }
 void Resize(){Width=o.round?o.diameter:o.w;Height=o.round?o.diameter:o.h;Opacity=o.opacity;if(resizing)InvalidateVisual();else RefreshMaps();}
 bool resizing;
 Point Grip(double w,double h){return o.round?new Point(w*.84,h*.84):new Point(w-13,h-13);}
 bool AtGrip(Point p){return !o.locked&&(p-Grip(ActualWidth,ActualHeight)).Length<20;}
 void Trim(DrawingContext d,double w,double h){
  var mid=new Point(w/2,h/2);
  if(o.rim){
   var pen=new Pen(B("#999999"),1);
   if(o.round){
    d.DrawEllipse(null,pen,mid,w/2-3,h/2-3);
    for(int i=0;i<60;i++){
     double a=i*Math.PI/30;Vector dir=new Vector(Math.Cos(a),Math.Sin(a));
     d.DrawLine(i%15==0?new Pen(Brushes.Cyan,2):pen,mid+dir*(w/2-4),mid+dir*(w/2-(i%5==0?13:7)));
    }
   }else d.DrawRoundedRectangle(null,pen,new Rect(2,2,w-4,h-4),5,5);
   d.PushTransform(new RotateTransform(Angle()+m.north-m.rotation,w/2,h/2));
   d.DrawText(new FormattedText("N",CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Consolas"),14,Brushes.Cyan,1),new Point(w/2-4,13));d.Pop();
  }
  if(!pass&&!o.locked&&(IsMouseOver||resizing)){
   var p=Grip(w,h);d.DrawEllipse(B("#ee151515"),new Pen(Brushes.Cyan,1),p,12,12);
   for(int i=-1;i<=1;i++)d.DrawLine(new Pen(Brushes.Cyan,1.5),p+new Vector(-4+i*3,4+i*3),p+new Vector(4+i*3,-4+i*3));
   if(resizing){
    var r=new Rect(mid.X-56,mid.Y-15,112,30);d.DrawRoundedRectangle(B("#ef111111"),null,r,5,5);
    var txt=new FormattedText((int)w+" × "+(int)h,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Consolas"),14,Brushes.Cyan,1);d.DrawText(txt,new Point(mid.X-txt.Width/2,mid.Y-8));
   }
  }
 }
 void Save(){if(tray==null)return;o.left=Left;o.top=Top;try{File.WriteAllText(file,json.Serialize(o));}catch(IOException){}}
 MenuItem Item(ItemsControl parent,string text,Action a,bool selected=false){
 var b=new MenuItem{Header=(selected?"✓   ":"     ")+text,IsChecked=selected};
 b.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='MenuItem'><Border Name='item' Background='#161616' CornerRadius='4' Padding='12,8' MinWidth='190'><ContentPresenter ContentSource='Header'/></Border><ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='item' Property='Background' Value='#333333'/><Setter Property='Foreground' Value='Cyan'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");b.Background=B("#141414");b.Foreground=selected?Brushes.Cyan:Brushes.White;parent.Items.Add(b);
 if(a!=null)b.Click+=(s,e)=>{a();if(!ending){Resize();Save();}e.Handled=true;};return b;}
 void Connect(){using(var dlg=new F.FolderBrowserDialog()){
 dlg.Description="选择 Escape from Tarkov 下的 Screenshots 文件夹";
 dlg.SelectedPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Escape from Tarkov","Screenshots");
 if(dlg.ShowDialog()==F.DialogResult.OK){folder=dlg.SelectedPath;last="";Scan();}}}
 void Help(){var win=new Window{Title="UT-TFM",Width=580,Height=460,Topmost=true,Content=new TextBox{Text="悬停浮窗后拖动右下角青色手柄调整尺寸，左键拖动浮窗，滚轮缩放，按住右键平移地图。设置请使用主窗口齿轮或右键托盘图标。选择地图后连接截图目录，每次游戏截图更新定位。仅供参考。青色点表示 PMC 撤离区域。\\n\\n".Replace("\\n","\n")+Read("license.txt"),TextWrapping=TextWrapping.Wrap,IsReadOnly=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(15)}};win.Show();}

 System.Windows.Controls.Primitives.Popup panel;
 int page;
 void Dismiss(){if(panel!=null)panel.IsOpen=false;}
 void Menu(){OpenPanel(null);}
 void OpenPanel(Button anchor,int selected=0){
  Dismiss();page=selected;
  panel=new System.Windows.Controls.Primitives.Popup{AllowsTransparency=true,StaysOpen=false,PlacementTarget=anchor,Placement=anchor==null?System.Windows.Controls.Primitives.PlacementMode.MousePoint:System.Windows.Controls.Primitives.PlacementMode.Bottom,HorizontalOffset=anchor==null?0:-227,VerticalOffset=5};
  PanelBody();panel.IsOpen=true;
 }
 Button ControlButton(Panel parent,string title,Action action,bool active=false){
  var b=new Button{Content=title,FontSize=13,Height=34,Margin=new Thickness(2),Cursor=Cursors.Hand,Template=toggleButton.Template,HorizontalContentAlignment=HorizontalAlignment.Center};
  Active(b,active);parent.Children.Add(b);
  b.Click+=(s,e)=>{action();if(!ending){Resize();Save();if(panel.IsOpen)PanelBody();}};
  return b;
 }
 Panel Line(Panel parent,int cols){
  var line=new System.Windows.Controls.Primitives.UniformGrid{Columns=cols};parent.Children.Add(line);return line;
 }
 void Caption(Panel parent,string name){
  var t=Txt(name,12,Brushes.Silver);t.Margin=new Thickness(4,12,0,5);parent.Children.Add(t);
 }
 void Switch(Panel parent,string title,bool on,Action change){
  var b=ControlButton(parent,"",change);b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.Background=Brushes.Transparent;
  var row=new DockPanel{Margin=new Thickness(10,0,10,0)};
  var track=new Border{Width=32,Height=17,Background=on?Brushes.Cyan:Brushes.DimGray,CornerRadius=new CornerRadius(9),Child=new System.Windows.Shapes.Ellipse{Fill=on?Brushes.Black:Brushes.White,Width=13,Height=13,Margin=new Thickness(2),HorizontalAlignment=on?HorizontalAlignment.Right:HorizontalAlignment.Left}};
  DockPanel.SetDock(track,Dock.Right);row.Children.Add(track);row.Children.Add(Txt(title,13,Brushes.White));b.Content=row;
 }
 void Slide(Panel parent,string title,double min,double max,double value,double step,string unit,Action<double> change){
  var row=new DockPanel{Margin=new Thickness(5,10,5,4)};parent.Children.Add(row);
  var caption=Txt(title,13,Brushes.White);caption.Width=84;row.Children.Add(caption);
  var amount=Txt(value.ToString("0.#")+unit,13,Brushes.Cyan);amount.Width=53;amount.TextAlignment=TextAlignment.Right;DockPanel.SetDock(amount,Dock.Right);row.Children.Add(amount);
  var slider=new Slider{SmallChange=step,Minimum=min,Maximum=max,Value=value,TickFrequency=step,IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,Foreground=Brushes.Cyan};
  slider.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Slider'><Grid Height='22' Background='Transparent'><Border Height='4' Background='#494949' CornerRadius='2'/><Track Name='PART_Track'><Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge'><RepeatButton.Template><ControlTemplate><Border Height='4' Background='Cyan' CornerRadius='2'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton><Track.Thumb><Thumb Width='14'><Thumb.Template><ControlTemplate><Ellipse Fill='Cyan' Stroke='#151515' Height='14'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb><Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Opacity='0'/></Track.IncreaseRepeatButton></Track></Grid></ControlTemplate>");
  slider.ValueChanged+=(s,e)=>{amount.Text=slider.Value.ToString("0.#")+unit;change(slider.Value);Opacity=o.opacity;InvalidateVisual();};
  slider.AddHandler(System.Windows.Controls.Primitives.Thumb.DragCompletedEvent,new System.Windows.Controls.Primitives.DragCompletedEventHandler((s,e)=>Save()));
  slider.LostKeyboardFocus+=(s,e)=>Save();slider.PreviewMouseUp+=(s,e)=>{Save();RefreshMaps();};row.Children.Add(slider);
 }
 TextBox SizeField(Panel parent,int n){
  var t=new TextBox{Text=n.ToString(),Foreground=Brushes.White,Background=B("#0d0d0d"),BorderBrush=B("#383838"),CaretBrush=Brushes.Cyan,FontSize=15,MaxLength=4,Height=34,Margin=new Thickness(2),TextAlignment=TextAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center};parent.Children.Add(t);return t;
 }
 ScrollViewer rail;Grid backdrop;Brush pattern;
 static readonly Brush[] inks={Brushes.Plum,Brushes.Cyan,Brushes.Gold,Brushes.LightGreen};
 void StyleMap(){
  badges.Clear();captions.Clear();RefreshMaps();
 }
 void Preset(int index){
  o.look=index==1?new Appearance{width=260,row=30,font=12,place=11,badge=11,shortCard=true,spacing=70,texture=false}:
   index==2?new Appearance{width=340,row=46,font=17,place=18,badge=16,spacing=85}:new Appearance();
  StyleMap();
 }
 void AppearancePage(Panel body){
  var a=o.look;
  Caption(body,"布局预设    /    标准可恢复本页默认值");
  var presets=Line(body,3);
  ControlButton(presets,"标准",()=>Preset(0));ControlButton(presets,"紧凑",()=>Preset(1));ControlButton(presets,"大字",()=>Preset(2));
  Caption(body,"侧栏    /    布局与信息");
  Slide(body,"侧栏宽度",260,380,a.width,5," px",v=>rail.Width=a.width=(int)v);
  Slide(body,"图层行高",30,50,a.row,1," px",v=>{a.row=(int)v;foreach(var b in rows)b.Height=a.row;});
  Slide(body,"图层字号",12,17,a.font,1," px",v=>{a.font=(int)v;RefreshMaps();});
  Switch(body,"显示图层数量",a.counts,()=>a.counts=!a.counts);
  Switch(body,"精简地图卡片",a.shortCard,()=>a.shortCard=!a.shortCard);
  Caption(body,"主地图    /    导航与背景");
  Switch(body,"指南针",a.compass,()=>a.compass=!a.compass);
  Switch(body,"等高线背景",a.texture,()=>a.texture=!a.texture);
  Slide(body,"地名字号",10,21,a.place,1," px",v=>{a.place=(int)v;captions.Clear();canvas.InvalidateVisual();});
  Caption(body,"任务地点    /    主地图与浮窗");
  var colors=Line(body,4);string[] names={"浅紫","青色","琥珀","薄荷"};
  for(int i=0;i<4;i++){int j=i;var b=ControlButton(colors,"◆ "+names[i],()=>a.tint=j,a.tint==i);if(a.tint!=i)b.Foreground=inks[i];else b.Background=inks[i];}
  Slide(body,"标记字号",10,18,a.badge,1," px",v=>{a.badge=(int)v;badges.Clear();canvas.InvalidateVisual();});
  Slide(body,"聚合距离",0,130,a.spacing,5," px",v=>{a.spacing=(int)v;canvas.InvalidateVisual();});
  Switch(body,"仅显示当前楼层",a.onlyFloor,()=>a.onlyFloor=!a.onlyFloor);
  if(!a.onlyFloor)Slide(body,"其他楼层",15,100,a.fade,5,"%",v=>{a.fade=(int)v;canvas.InvalidateVisual();});
  Switch(body,"隐藏已完成任务",a.hideDone,()=>a.hideDone=!a.hideDone);
  Switch(body,"浮窗显示任务地点",a.mini,()=>a.mini=!a.mini);
 }
 void PanelBody(){
  var body=new StackPanel{Margin=new Thickness(14,12,14,14)};
  var shell=new Border{Width=352,Background=B("#161616"),BorderBrush=B("#424242"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Child=new ScrollViewer{Content=body,MaxHeight=Math.Min(660,SystemParameters.WorkArea.Height-45),VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
  shell.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape)Dismiss();if(e.Key==Key.F8&&!e.IsRepeat){e.Handled=true;PassClicks(!pass);PanelBody();}};
  var head=new DockPanel{Margin=new Thickness(2,0,2,10)};body.Children.Add(head);
  var close=ControlButton(head,"✕",Dismiss);close.Width=32;DockPanel.SetDock(close,Dock.Right);
  var logo=Txt("UT-TFM",17,Brushes.Cyan);logo.FontWeight=FontWeights.Bold;head.Children.Add(logo);
  head.Children.Add(Txt("    /    "+m.name+"   ·   "+(folder==""?"未连接":"监听中"),12,Brushes.Silver));
  var tabs=Line(body,5);ControlButton(tabs,"外观",()=>page=4,page==4);ControlButton(tabs,"浮窗",()=>page=0,page==0);ControlButton(tabs,"地图",()=>page=1,page==1);ControlButton(tabs,"任务",()=>page=3,page==3);ControlButton(tabs,"应用",()=>page=2,page==2);
  if(page==4){AppearancePage(body);}else if(page==0){
   Switch(body,"鼠标穿透  ·  主窗口按 F8 切换",pass,()=>PassClicks(!pass));
   Caption(body,"窗口形状");
   var shapes=Line(body,2);
   ControlButton(shapes,"○   圆形",()=>o.round=true,o.round);ControlButton(shapes,"▭   矩形",()=>o.round=false,!o.round);
   Caption(body,o.round?"直径    /    160 – 2160":"宽度 × 高度    /    160 – 3840 × 120 – 2160");
   var fields=Line(body,o.round?2:3);var width=SizeField(fields,o.round?o.diameter:o.w);var height=o.round?null:SizeField(fields,o.h);
   var warn=Txt("",12,Brushes.Orange);warn.Visibility=Visibility.Collapsed;
   
   Action submit=()=>{
    int x,y=o.h;
    if(!int.TryParse(width.Text,out x)||x<160||x>(o.round?2160:3840)||(!o.round&&(!int.TryParse(height.Text,out y)||y<120||y>2160))){warn.Text="  请输入上述范围内的整数";warn.Visibility=Visibility.Visible;return;}
    SetSize(x,y);Save();PanelBody();
   };
   var apply=new Button{Content="应用尺寸",Template=toggleButton.Template,Cursor=Cursors.Hand,Height=34,Margin=new Thickness(2),Foreground=Brushes.Cyan,Background=B("#292929")};fields.Children.Add(apply);apply.Click+=(s,e)=>submit();
   fields.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;submit();}};body.Children.Add(warn);
   var presets=Line(body,3);
   foreach(int n in new[]{280,420,600})ControlButton(presets,o.round?n.ToString():n+" × "+(n*3/4),()=>SetSize(n,n*3/4));
   Caption(body,"地图显示");
   Slide(body,"浮窗不透明度",5,100,Math.Round(o.opacity*100),1,"%",v=>o.opacity=v/100);
   Slide(body,"视野浓度",0,100,o.pov,5,"%",v=>{o.pov=(int)v;canvas.InvalidateVisual();});
   Slide(body,"底色强度",0,100,o.shade,1,"%",v=>o.shade=(int)v);
   Slide(body,"地图缩放",1,16,o.zoom,.5,"×",v=>{o.zoom=v;if(!located){o.follow=false;center=new Point(m.W/2,m.H/2);}});
   Switch(body,"显示刻度环与方向标",o.rim,()=>o.rim=!o.rim);
   Switch(body,"锁定浮窗位置和尺寸",o.locked,()=>o.locked=!o.locked);
   Caption(body,"拖动浮窗右下方调整大小，按住右键平移地图");
   var actions=Line(body,2);ControlButton(actions,"重置浮窗",()=>{o.w=o.diameter=420;o.h=310;o.zoom=3;o.opacity=1;o.shade=0;o.pov=30;o.rim=o.locked=false;PassClicks(false);Left=Top=40;center=located?player:new Point(m.W/2,m.H/2);o.follow=true;});
   ControlButton(actions,IsVisible?"关闭置顶浮窗":"开启置顶浮窗",Toggle,true);
  }else if(page==1){
   Caption(body,"旋转方式  ·  主地图与浮窗同步");
   var angles=Line(body,3);
   ControlButton(angles,"自定义",()=>o.mode=0,o.mode==0);
   ControlButton(angles,"北向上",()=>o.mode=1,o.mode==1);
   ControlButton(angles,"朝向向上",()=>o.mode=2,o.mode==2);
   if(o.mode==0){
    Slide(body,"顺时针",0,359,o.angle,1,"°",v=>{o.angle=(int)v;dial.RenderTransform=new RotateTransform(Angle()+m.north-m.rotation);canvas.InvalidateVisual();});
    Caption(body,"聚焦滑块后可用方向键微调 1°");
    var quick=Line(body,4);foreach(int a in new[]{0,90,180,270})ControlButton(quick,a+"°",()=>o.angle=a,a==o.angle);
   }
   Caption(body,"切换地图");var mapsPanel=Line(body,3);
   for(int i=0;i<maps.Length;i++){int j=i;ControlButton(mapsPanel,maps[j].name,()=>SelectMap(j),o.map==j);}
   Caption(body,"楼层");var levels=Line(body,5);ControlButton(levels,"自动",()=>o.auto=true,o.auto);
   foreach(var f in m.floors)ControlButton(levels,f.n<0?"B1":f.n+"F",()=>{o.auto=false;floor=f.n;Build();},!o.auto&&floor==f.n);
   Caption(body,"显示与定位");
   Switch(body,"卫星图  ·  在线",o.satellite,ToggleSatellite);
   Switch(body,"自动跟随",o.follow,()=>{o.follow=!o.follow;if(o.follow&&located)center=mainCenter=player;});
   Switch(body,"彩色地图",o.color,()=>{o.color=!o.color;Build();});
   Switch(body,"地点名称",o.names,()=>SetLayer(0,!o.names));Switch(body,"PMC 撤离点",o.exits,()=>SetLayer(1,!o.exits));
   ControlButton(body,"浮窗复位全图",()=>{o.follow=false;o.zoom=1;center=new Point(m.W/2,m.H/2);});
  }else if(page==3){TaskPage(body);}else{
   Caption(body,"截图定位");ControlButton(body,folder==""?"连接游戏截图目录":"断开并清除位置",()=>{Dismiss();if(folder=="")Connect();else{folder="";SelectMap(o.map);}});
   Caption(body,"程序");ControlButton(body,"返回主地图",()=>{Dismiss();Restore();});
   ControlButton(body,"操作说明与地图许可",()=>{Dismiss();Help();});
   ControlButton(body,"退出程序",()=>{Dismiss();host.Close();}).Foreground=Brushes.LightSalmon;
  }
  var oldShell=panel.Child as Border;
  if(page==4&&oldShell!=null&&Object.Equals(oldShell.Tag,4))((ScrollViewer)shell.Child).ScrollToVerticalOffset(((ScrollViewer)oldShell.Child).VerticalOffset);
  shell.Tag=page;panel.Child=shell;
 }

 // Tile calibration from the-hideout/tarkov-dev src/data/maps.json.
 // Both maps use the same rotated game axes, but have different origins.
 sealed class Source {
  public string root;public double factor,left,top;public int size,min;
  public Source(string url,double a,double b,double d,int tile,int z){
   root=url;factor=a;left=b;top=d;size=tile;min=z;
  }
  public Point Origin(Map map){return map.XY(new Spot())-new Vector(left/factor,top/factor);}
 }
 static readonly Dictionary<string,Source> sources=new Dictionary<string,Source>{
  {"Customs/-1",new Source("https://assets.tarkov.dev/maps/customs_26-12-18/underground/",0.23896557775529176,168.6241482183996,136.3617596092633,256,2)},
  {"Customs/1",new Source("https://assets.tarkov.dev/maps/customs_26-12-18/main/",0.23896557775529176,168.6241482183996,136.3617596092633,256,2)},
  {"Customs/2",new Source("https://assets.tarkov.dev/maps/customs_26-12-18/2nd/",0.23896557775529176,168.6241482183996,136.3617596092633,256,2)},
  {"Customs/3",new Source("https://assets.tarkov.dev/maps/customs_26-12-18/3rd/",0.23896557775529176,168.6241482183996,136.3617596092633,256,2)},
  {"Woods/1",new Source("https://assets.tarkov.dev/maps/woods/main_0.16/",0.1855,112.95,167.85,256,2)},
  {"Factory/-1",new Source("https://assets.tarkov.dev/maps/factory_v3/tunnels/",1.629765625,119.85296406250002,139.41015156250003,256,1)},
  {"Factory/1",new Source("https://assets.tarkov.dev/maps/factory_v3/main/",1.629765625,119.85296406250002,139.41015156250003,256,1)},
  {"Factory/2",new Source("https://assets.tarkov.dev/maps/factory_v3/2nd/",1.629765625,119.85296406250002,139.41015156250003,256,1)},
  {"Factory/3",new Source("https://assets.tarkov.dev/maps/factory_v3/3rd/",1.629765625,119.85296406250002,139.41015156250003,256,1)},
  {"Ground Zero/-1",new Source("https://assets.tarkov.dev/maps/groundzero/garage/",0.524,167.3,65.1,256,1)},
  {"Ground Zero/1",new Source("https://assets.tarkov.dev/maps/groundzero/main_summer/",0.524,167.3,65.1,256,1)},
  {"Ground Zero/2",new Source("https://assets.tarkov.dev/maps/groundzero/2nd/",0.524,167.3,65.1,256,1)},
  {"Ground Zero/3",new Source("https://assets.tarkov.dev/maps/groundzero/3rd/",0.524,167.3,65.1,256,1)},
  {"Interchange/1",new Source("https://assets.tarkov.dev/maps/interchange_summer/main/",0.23344884187488602,149.40725879992706,129.91593048969543,256,1)},
  {"Shoreline/1",new Source("https://assets.tarkov.dev/maps/shoreline/main_summer/",0.16,83.2,111.1,256,2)},
  {"Reserve/-1",new Source("https://assets.tarkov.dev/maps/reserve/bunkers/",0.395,122,137.65,256,2)},
  {"Reserve/1",new Source("https://assets.tarkov.dev/maps/reserve/main/",0.395,122,137.65,256,2)},
  {"The Lab/1",new Source("https://assets.tarkov.dev/maps/labs_v4/1st/",0.575,281.2,193.7,175,2)},
  {"Terminal/1",new Source("https://maps.tarkov.dev/terminal/satellite/",0.2612244897959184,109.71428571428572,143.67346938775512,256,1)}
 };
 readonly Dictionary<string,ImageSource> images=new Dictionary<string,ImageSource>();

 readonly HashSet<string> fetching=new HashSet<string>();
 readonly Dictionary<string,DateTime> failed=new Dictionary<string,DateTime>();
 Button satellite;
 TextBlock satStatus;
 Source CurrentSource(){
  Source source;sources.TryGetValue(m.title+"/"+floor,out source);return source;
 }
 void ToggleSatellite(){largeTiles=smallTiles=null;o.satellite=!o.satellite;if(o.satellite)failed.Clear();RefreshMaps();}
 static ImageSource DownloadTile(string url){
  var req=(System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
  req.ServicePoint.ConnectionLimit=6;
  req.UserAgent="UT-TFM/1.0 (https://github.com/Huh-DIETHGOD/UT-TFM)";
  req.Timeout=6500;req.ReadWriteTimeout=6500;req.AllowAutoRedirect=false;
  using(var resp=(System.Net.HttpWebResponse)req.GetResponse())
  using(var stream=resp.GetResponseStream())
  using(var buffer=new MemoryStream()){
   var bytes=new byte[8192];int n;
   while((n=stream.Read(bytes,0,bytes.Length))>0){
    if(buffer.Length+n>2097152)throw new InvalidDataException();buffer.Write(bytes,0,n);
   }
   buffer.Position=0;
   var img=new System.Windows.Media.Imaging.BitmapImage();img.BeginInit();
   img.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
   img.DecodePixelWidth=256;img.StreamSource=buffer;img.EndInit();img.Freeze();return img;
  }
 }

 sealed class Cell {
  public string url;
  public DrawingGroup art=new DrawingGroup();
  public double priority;
  public bool loaded,bad;
 }
 sealed class TileView {
  public Source source;
  public int z,x0,x1,y0,y1;
  public DrawingGroup art=new DrawingGroup();
  public Dictionary<string,Cell> cells=new Dictionary<string,Cell>();
 }
 TileView largeTiles,smallTiles;
 readonly LinkedList<string> recent=new LinkedList<string>();
 readonly Dictionary<string,LinkedListNode<string>> nodes=new Dictionary<string,LinkedListNode<string>>();
 ImageSource Cached(string url){
  LinkedListNode<string> n;
  if(!nodes.TryGetValue(url,out n))return null;
  recent.Remove(n);recent.AddFirst(n);return images[url];
 }
 void Remember(string url,ImageSource img){
  if(Cached(url)!=null)return;
  while(recent.Count>=240){
   string key=recent.Last.Value;recent.RemoveLast();nodes.Remove(key);images.Remove(key);
  }
  nodes[url]=recent.AddFirst(url);images[url]=img;
 }
 static string TileKey(Source src,int z,int x,int y){return src.root+z+"/"+x+"/"+y+".png";}
 static void SetImage(Cell cell,ImageSource img){
  using(var dc=cell.art.Open())dc.DrawImage(img,new Rect(0,0,1,1));
  cell.loaded=true;
 }
 void Preview(Cell cell,Source src,int z,int x,int y){
  // Crop an existing ancestor to this tile, including negative tile coordinates.
  for(int parent=z-1;parent>=src.min;parent--){
   int span=1<<(z-parent),px=x>>(z-parent),py=y>>(z-parent);
   var img=Cached(TileKey(src,parent,px,py));if(img==null)continue;
   cell.art.ClipGeometry=new RectangleGeometry(new Rect(0,0,1,1));
   using(var dc=cell.art.Open())dc.DrawImage(img,new Rect(px*span-x,py*span-y,span,span));
   return;
  }
  if(z==6)return;
  using(var dc=cell.art.Open()){
   for(int i=0;i<2;i++)for(int j=0;j<2;j++){
    var child=Cached(TileKey(src,z+1,x*2+i,y*2+j));
    if(child!=null)dc.DrawImage(child,new Rect(i*.5,j*.5,.5,.5));
   }
  }
 }
 void UpdateTileStatus(){
  if(largeTiles==null||satStatus==null||!o.satellite)return;
  int waiting=0,missing=0;
  foreach(var c in largeTiles.cells.Values)if(c.bad)missing++;else if(!c.loaded)waiting++;
  string state=waiting>0?"卫星图加载中…":missing==0?"卫星图  ·  Tarkov.dev":missing==largeTiles.cells.Count?"卫星图不可用，显示离线底图":"部分区域使用离线底图";
  if(satStatus.Text!=state)satStatus.Text=state;
 }
 void FinishTile(TileView layer,string key,ImageSource img){
  Cell cell;
  if(layer==null||!layer.cells.TryGetValue(key,out cell))return;
  if(img==null)cell.bad=true;else SetImage(cell,img);
 }
 void Consider(TileView layer,ref Cell best){
  if(layer==null||layer.source!=CurrentSource())return;
  foreach(var c in layer.cells.Values)
   if(!c.loaded&&!c.bad&&(best==null||c.priority<best.priority)&&!fetching.Contains(c.url))best=c;
 }
 bool pumpQueued;
 void ScheduleTiles(){
  if(pumpQueued||fetching.Count>=6)return;
  pumpQueued=true;
  Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
   pumpQueued=false;
   if(ending||!o.satellite)return;
   while(fetching.Count<6){
    Cell best=null;
    if(host!=null&&host.WindowState!=WindowState.Minimized)Consider(largeTiles,ref best);
    if(IsVisible)Consider(smallTiles,ref best);
    if(best==null)break;
    FetchTile(best.url);
   }
  }));
 }
 void TestTiles(){
  SelectMap(0);o.satellite=true;
  var src=CurrentSource();
  var bmp=System.Windows.Media.Imaging.BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{0,255,255,255},4);bmp.Freeze();
  var v=new DrawingVisual();var transform=Matrix.Identity;
  using(var ctx=v.RenderOpen()){
   DrawSatellite(ctx,transform,900,480,1,true);
   DrawSatellite(ctx,transform,320,320,1,false);
  }
  var original=largeTiles;
  if(original==null||original.cells.Count==0)throw new Exception("no visible tiles");
  foreach(var pair in original.cells){
   Remember(pair.Key,bmp);FinishTile(largeTiles,pair.Key,bmp);FinishTile(smallTiles,pair.Key,bmp);
  }
  if(smallTiles.cells.Values.Any(c=>!c.loaded))throw new Exception("shared cache");
  var check=new System.Windows.Media.Imaging.RenderTargetBitmap(900,480,96,96,PixelFormats.Pbgra32);
  check.Render(v);var px=new byte[4];check.CopyPixels(new Int32Rect(55,55,1,1),px,4,0);
  if(px[3]!=255)throw new Exception("retained tile rendering");
  for(int i=0;i<120;i++)using(var ctx=v.RenderOpen())DrawSatellite(ctx,transform,900,480,1,true);
  if(!Object.ReferenceEquals(original,largeTiles))throw new Exception("batch reuse");
  using(var ctx=v.RenderOpen())DrawSatellite(ctx,new Matrix(2,0,0,2,0,0),900,480,2,true);
  if(!largeTiles.cells.Values.Any(c=>!c.art.Bounds.IsEmpty))throw new Exception("zoom preview");
  o.satellite=false;largeTiles=smallTiles=null;images.Clear();recent.Clear();nodes.Clear();
  Console.WriteLine("Tile reuse 120 frames, zoom and dual views OK");
 }
 void FetchTile(string url){
  if(!fetching.Add(url))return;
  System.Threading.ThreadPool.QueueUserWorkItem(_=>{
   ImageSource image=null;
   try{image=DownloadTile(url);}catch(Exception){ }
   if(Dispatcher.HasShutdownStarted)return;
   Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
    fetching.Remove(url);if(ending)return;
    if(image==null){
     if(failed.Count>=512)failed.Clear();
     failed[url]=DateTime.UtcNow.AddMinutes(2);
    }else{Remember(url,image);failed.Remove(url);}
    if(!o.satellite)return;
    FinishTile(largeTiles,url,image);FinishTile(smallTiles,url,image);
    UpdateTileStatus();ScheduleTiles();
   }));
  });
 }
 void DrawSatellite(DrawingContext dc,Matrix view,double w,double h,double ratio,bool main){
  Source src=CurrentSource();if(src==null||!view.HasInverse)return;
  var inv=view;inv.Invert();
  Rect extent=new MatrixTransform(inv).TransformBounds(new Rect(0,0,w,h));
  extent.Intersect(new Rect(0,0,m.W,m.H));if(extent.IsEmpty)return;
  var layer=main?largeTiles:smallTiles;
  int zoom=Limit((int)Math.Ceiling(Math.Log(ratio/src.factor,2)),src.min,6);
  if(layer!=null&&layer.source==src){
   double density=ratio/(src.factor*(1<<layer.z));
   if(density>=.46&&density<=1.12)zoom=layer.z;
  }
  double step=src.size/(src.factor*(1<<zoom));
  while(zoom>src.min&&(extent.Width/step+2)*(extent.Height/step+2)>84){zoom--;step*=2;}
  var origin=src.Origin(m);
  int x0=(int)Math.Floor((extent.Left-origin.X)/step),x1=(int)Math.Floor((extent.Right-origin.X)/step);
  int y0=(int)Math.Floor((extent.Top-origin.Y)/step),y1=(int)Math.Floor((extent.Bottom-origin.Y)/step);
  if(layer==null||layer.source!=src||layer.z!=zoom||x0!=layer.x0||x1!=layer.x1||y0!=layer.y0||y1!=layer.y1){
   layer=new TileView{source=src,z=zoom,x0=x0,x1=x1,y0=y0,y1=y1};
   layer.art.ClipGeometry=new RectangleGeometry(new Rect(0,0,m.W,m.H));
   using(var batch=layer.art.Open()){
    for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){
     string url=TileKey(src,zoom,x,y);
     double dx=(x-(x0+x1)*.5)/(1+x1-x0),dy=(y-(y0+y1)*.5)/(1+y1-y0);
     var c=new Cell{url=url,priority=dx*dx+dy*dy};
     layer.cells.Add(url,c);
     var img=Cached(url);DateTime retry;
     if(img!=null)SetImage(c,img);
     else{
      Preview(c,src,zoom,x,y);
      c.bad=failed.TryGetValue(url,out retry)&&retry>DateTime.UtcNow;
     }
     double width=step+.4/ratio;
     batch.PushTransform(new MatrixTransform(width,0,0,width,origin.X+x*step,origin.Y+y*step));
     batch.DrawDrawing(c.art);batch.Pop();
    }
   }
   if(main){largeTiles=layer;UpdateTileStatus();}else smallTiles=layer;
   ScheduleTiles();
  }
  dc.DrawDrawing(layer.art);
 }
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

 static readonly string[] keys={"label","pmc","scav","transit","spawn","boss","key","power","mine","boundary","marksman","stairs","questPin"};
 static readonly string[] labels={"地点名称","PMC 撤离点","SCAV 撤离点","转移点","PMC 出生点","BOSS 刷新区","钥匙房","电源开关","雷区","狙击手区域","狙击 SCAV 参考区","楼梯","任务地点"};
 static readonly string[] symbols={"◎","⇥","⇥","⇄","▲","☠","⚿","ϟ","⚠","◇","▱","⌁","◆"};
 bool Enabled(int i){if(i==12)return o.showTasks;if(i==11)return o.showStairs;if(i>=8)return (o.riskLayers&(1<<(i-8)))!=0;return i==0?o.names:i==1?o.exits:(o.bits&(1<<i))!=0;}

 sealed class Hit {
  public Spot spot;public Rect box;public Point at;
  public Hit(Spot s,Rect r,Point q){spot=s;box=r;at=q;}
 }
 readonly List<Hit> mainHits=new List<Hit>(),miniHits=new List<Hit>();
 Spot mainTip,miniTip;
 readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
 readonly long[] until=new long[13];
 readonly DispatcherTimer pulses=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(40)};
 void RedrawPins(){InvalidateVisual();if(canvas!=null)canvas.InvalidateVisual();}
 void TickPins(){
  if(!until.Any(t=>t>clock.ElapsedMilliseconds))pulses.Stop();
  RedrawPins();
 }
 void ChoosePin(bool main,Point pt){
  if(o.showTasks&&(main||o.look.mini)){
   var group=(main?mainTasks:miniTasks).LastOrDefault(g=>g.box.Contains(pt)||(g.at-pt).LengthSquared<=25);
   if(group!=null){OpenCatalogFor(group.entries);return;}
  }
  var near=(main?mainHits:miniHits).Where(h=>h.box.Contains(pt)).OrderBy(h=>h.spot.k=="stairs").ThenBy(h=>(h.at-pt).LengthSquared).Select(h=>h.spot).ToList();
  var inverse=main?mainViewMatrix:miniViewMatrix;
  if(floor==1&&inverse.HasInverse){
   inverse.Invert();var mapPoint=inverse.Transform(pt);
   if(main)mainAreaPin=mapPoint;else miniAreaPin=mapPoint;
   foreach(var p in m.points)if(p.area!=null&&Enabled(Array.IndexOf(keys,p.k))&&p.area.Bounds.Contains(mapPoint)&&p.area.FillContains(mapPoint)){if(p.k=="marksman")near.Insert(0,p);else near.Add(p);}
  }
  Spot old=main?mainTip:miniTip;
  Spot chosen=near.Count==0?null:near[(near.IndexOf(old)+1)%near.Count];
  if(main)mainTip=chosen;else miniTip=chosen;
  RedrawPins();
 }
 static string PinTitle(Spot p){
  string title=(p.t??"").Trim();
  if(title.Length==0)return labels[Array.IndexOf(keys,p.k)];
  return (p.k=="pmc"||p.k=="scav")&&!title.Contains("撤离")?title+"撤离点":title;
 }
 void PinEffects(DrawingContext dc,List<Hit> hits,Spot selected,double w,double h,bool round){
  long now=clock.ElapsedMilliseconds;
  if(pulses.IsEnabled)foreach(var hit in hits){
   long left=until[Array.IndexOf(keys,hit.spot.k)]-now;if(left<=0)continue;
   double intensity=.5-.5*Math.Cos(left*Math.PI/250);
   dc.PushOpacity(.14+.86*intensity);
   var pad=hit.box;pad.Inflate(3+4*intensity,3+4*intensity);
   dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(40,0,255,255)),new Pen(Brushes.Cyan,2),pad,pad.Height/2,pad.Height/2);
   dc.Pop();
  }
  if(selected==null||w<80||h<80)return;
  var target=hits.FirstOrDefault(v=>v.spot==selected);
  if(target==null&&(selected.area==null||floor!=1))return;
  bool isMain=hits==mainHits;
  var q=target!=null?target.at:(isMain?mainViewMatrix:miniViewMatrix).Transform(isMain?mainAreaPin:miniAreaPin);if(q.X<0||q.Y<0||q.X>w||q.Y>h)return;
  var limit=Math.Min(280,round?w*.72:w-16);
  var name=new FormattedText(PinTitle(selected),CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Microsoft YaHei UI"),14,Brushes.White,1);
  name.MaxTextWidth=limit-20;name.MaxLineCount=2;name.Trimming=TextTrimming.CharacterEllipsis;
  int category=Array.IndexOf(keys,selected.k);var kind=labels[category];
  if(located&&w>240&&selected.area==null)kind+="   ·   "+(m.XY(selected)-player).Length.ToString("0")+" m";
  var info=new FormattedText(kind,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Microsoft YaHei UI"),12,category>=8?RiskColor(category):Brushes.Cyan,1);
  info.MaxTextWidth=limit-20;
  double width=Math.Min(limit,Math.Max(name.Width,info.Width)+20),height=name.Height+info.Height+18;
  double x=Math.Max(6,Math.Min(w-width-6,q.X-width/2)),y=q.Y>height+24?q.Y-height-18:q.Y+18;
  y=Math.Max(6,Math.Min(h-height-6,y));
  if(round){
   x=(w-width)/2;
   double room=Math.Sqrt(Math.Max(0,w*w/4-width*width/4))-3;
   y=Math.Max(h/2-room,Math.Min(h/2+room-height,y));
  }
  if(selected.area==null)dc.DrawEllipse(null,new Pen(Brushes.Cyan,2),q,14,14);
  dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(246,15,17,18)),new Pen(Brushes.Cyan,1),new Rect(x,y,width,height),6,6);
  dc.DrawText(info,new Point(x+10,y+6));dc.DrawText(name,new Point(x+10,y+10+info.Height));
 }
 void SetLayer(int i,bool on){
  if(on&&!Enabled(i)){until[i]=clock.ElapsedMilliseconds+1500;pulses.Start();}
  if(!on){until[i]=0;if(mainTip!=null&&mainTip.k==keys[i])mainTip=null;if(miniTip!=null&&miniTip.k==keys[i])miniTip=null;}
 if(i==12){o.showTasks=on;return;}if(i==11){o.showStairs=on;return;}
 if(i>=8){if(on)o.riskLayers|=1<<(i-8);else o.riskLayers&=~(1<<(i-8));return;}
 if(i==0)o.names=on;else if(i==1)o.exits=on;else if(on)o.bits|=1<<i;else o.bits&=~(1<<i);}
 Button[] rows=new Button[15];
 Button card,all,manual,maxBtn;
 TextBlock hint,dial,coords;
 StackPanel floors;
 TextBox query;
 Spot focus;
 bool placing,measuring;
 Button ruler;
 List<Point> marks=new List<Point>();
 static Geometry KeyIcon(){return Geometry.Parse("M0 15 L8 7 M3 12 L6 15 M5 10 L7 12 M8 7 A4 4 0 1 1 8.01 7.01");}
 readonly Dictionary<int,DrawingGroup> icons=new Dictionary<int,DrawingGroup>();
 readonly Dictionary<Spot,FormattedText> captions=new Dictionary<Spot,FormattedText>();
 static readonly Brush labelShade=new SolidColorBrush(Color.FromArgb(170,16,16,16));
 void Mark(DrawingContext dc,Point q,int i,bool selected){
  int key=selected?100:i;DrawingGroup shape;
  if(!icons.TryGetValue(key,out shape)){
   shape=new DrawingGroup();
   using(var draw=shape.Open())DrawSymbol(draw,new Point(),i,selected);
   shape.Freeze();icons.Add(key,shape);
  }
  dc.PushTransform(new TranslateTransform(q.X,q.Y));dc.DrawDrawing(shape);dc.Pop();
 }

 // Stairs are anchored in local SVG coordinates. Resolve nested definitions
 // and transforms once, before rendering either map.
 static readonly Brush stepInk=new SolidColorBrush(Color.FromArgb(219,189,211,218));
 static readonly Brush stepShadow=new SolidColorBrush(Color.FromArgb(165,12,19,21));
 static Geometry StepPath(){return Geometry.Parse("M-6 5 H-3 V2 H0 V-1 H3 V-4 H6");}
 static void AddStep(Map map,int level,List<Spot> pins,Point pt,string direction){
  if(pt.X<0||pt.Y<0||pt.X>map.W||pt.Y>map.H)return;
  if(pins.Any(pin=>pin.stairFloor==level&&(map.XY(pin)-pt).Length<.6))return;
  string prefix=(level<0?"B1":level+"F");
  var spot=new Spot{k="stairs",stairFloor=level,t=prefix+" 楼梯 "+(pins.Count(pin=>pin.stairFloor==level)+1)+direction};
  if(map.rotation==90){spot.x=map.bounds[0][0]-pt.Y;spot.z=map.bounds[1][1]-pt.X;}
  else if(map.rotation==270){spot.x=map.bounds[1][0]+pt.Y;spot.z=map.bounds[0][1]+pt.X;}
  else{spot.x=map.bounds[0][0]-pt.X;spot.z=map.bounds[0][1]+pt.Y;}
  pins.Add(spot);
 }
 static void WalkSteps(Map map,int level,List<Spot> pins,Dictionary<string,XElement> refs,XElement el,Matrix mat,bool step,bool arrows,int depth){
  if(depth>24)return;
  var tag=el.Name.LocalName;
  if(tag=="defs")return;
  step|=attr(el,"class").Split(' ').Contains("stairs");
  arrows|=map.id=="the-lab"&&attr(el,"id")=="Arrows";
  if(!step&&!arrows&&tag!="g"&&tag!="use")return;
  foreach(Match tr in Regex.Matches(attr(el,"transform"),@"(translate|scale)\(([^)]+)\)")){
   var v=Regex.Split(tr.Groups[2].Value.Trim(),@"[,\s]+").Select(D).ToArray();
   if(tr.Groups[1].Value=="scale")mat.ScalePrepend(v[0],v.Length>1?v[1]:v[0]);
   else mat.TranslatePrepend(v[0],v.Length>1?v[1]:0);
  }
  if(tag=="g"){foreach(var child in el.Elements())WalkSteps(map,level,pins,refs,child,mat,step,arrows,depth+1);return;}
  if(tag=="use"){
   var link=el.Attributes().FirstOrDefault(a=>a.Name.LocalName=="href");XElement def;
   if(link!=null&&refs.TryGetValue(link.Value,out def)){
    double dx,dy;double.TryParse(attr(el,"x"),out dx);double.TryParse(attr(el,"y"),out dy);
    mat.TranslatePrepend(dx,dy);WalkSteps(map,level,pins,refs,def,mat,step,arrows,depth+1);
   }
   return;
  }
  if(tag!="path")return;
  string dir="";
  if(arrows){
   var style=attr(el,"style");
   if(style.Contains("fill:red"))dir=" · 下行";else if(style.Contains("#0bb300"))dir=" · 上行";else return;
  }
  var path=PathGeometry.CreateFromGeometry(Geometry.Parse("F1 "+attr(el,"d")));
  foreach(var fig in path.Figures){
   var box=new PathGeometry(new[]{fig}).Bounds;
   if(box.IsEmpty||box.Width<.01||box.Height<.01)continue;
   AddStep(map,level,pins,mat.Transform(new Point(box.X+box.Width/2,box.Y+box.Height/2)),dir);
  }
 }
 static void IndexSteps(){
  foreach(var map in maps){
   var pins=new List<Spot>();
   if(map.svg.Contains("stairs")||map.id=="the-lab"){
    var root=XElement.Parse(map.svg);
    var refs=new Dictionary<string,XElement>();
    foreach(var el in root.Descendants())if(attr(el,"id")!="")refs["#"+attr(el,"id")]=el;
    var vb=attr(root,"viewBox").Split(' ').Select(D).ToArray();
    var mat=new Matrix(map.W/vb[2],0,0,map.H/vb[3],0,0);
    foreach(var f in map.floors)foreach(var el in root.Elements().Where(v=>attr(v,"id")==f.id||attr(v,"data-keep-with-group")==f.id))
     WalkSteps(map,f.n,pins,refs,el,mat,false,false,0);
   }
   foreach(var exit in map.points.Where(p=>p.k=="pmc"&&p.t.Contains("楼梯")))AddStep(map,1,pins,map.XY(exit)," · "+exit.t);
   map.points=map.points.Concat(pins).ToArray();
  }
 }
 void DrawSteps(DrawingContext dc,Matrix view,double w,double h,bool main,List<Hit> hits){
  if(!Enabled(11))return;
  double zoom=main?mainZoom:(located||!o.follow?o.zoom:1);
  double size=main?Math.Min(1.12,.72+.12*(zoom-1)):Math.Min(.94,.64+.09*(zoom-1));
  var selected=main?mainTip:miniTip;
  foreach(var p in m.points.Where(v=>v.stairFloor==floor&&v.k=="stairs").OrderByDescending(v=>v==selected||v==focus)){
   var pt=view.Transform(m.XY(p));
   if(pt.X<0||pt.Y<0||pt.X>w||pt.Y>h)continue;
   if(hits.Any(a=>a.spot.k=="stairs"&&(a.at-pt).LengthSquared<144))continue;
   var actual=pt;
   if(hits.Any(a=>a.box.Contains(actual))){
    pt.Y-=18;
    if(pt.Y<6||hits.Any(a=>a.box.Contains(pt)))continue;
   }
   dc.PushTransform(new TranslateTransform(pt.X,pt.Y));dc.PushTransform(new ScaleTransform(size,size));
   Mark(dc,new Point(),11,false);dc.Pop();dc.Pop();
   hits.Add(new Hit(p,new Rect(pt.X-7,pt.Y-7,14,14),pt));
  }
 }
 void DrawSymbol(DrawingContext dc,Point q,int i,bool selected){
  if(i==11){
   var path=StepPath();
   dc.DrawGeometry(null,new Pen(stepShadow,3.6),path);
   dc.DrawGeometry(null,new Pen(stepInk,1.65),path);return;
  }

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
  Active(satellite,o.satellite);satStatus.Visibility=o.satellite?Visibility.Visible:Visibility.Collapsed;
  if(o.satellite&&CurrentSource()==null)satStatus.Text="本地图或楼层暂无卫星图，显示离线底图";
  canvas.InvalidateVisual();
  RefreshJournal();
  toggleButton.Content=IsVisible&&pass?"穿透中 · 关闭浮窗":IsVisible?"▣  关闭浮窗":"▣  置顶浮窗";
  Active(toggleButton,IsVisible);
  connectButton.Content=folder==""?"▱  连接截图目录":"断开连接";
  status.Text=folder==""?"●  未连接":located?"●  已定位":"●  等待截图";
  status.Foreground=folder==""?Brushes.Silver:Brushes.Cyan;
  rail.Width=o.look.width;backdrop.Background=o.look.texture?pattern:B("#151515");
  dial.Visibility=o.look.compass?Visibility.Visible:Visibility.Collapsed;
  card.Height=o.look.shortCard?54:112;
  var info=new StackPanel();
  var title=Txt(m.name+"   ﹀",23,Brushes.White);title.FontWeight=FontWeights.Bold;info.Children.Add(title);
  if(!o.look.shortCard)info.Children.Add(Txt(m.title.ToUpperInvariant(),12,Brushes.Cyan));
  if(!o.look.shortCard)info.Children.Add(Txt("\n◷  "+m.time+" 分钟      ♙  "+m.players+" 人",12,Brushes.White));
  card.Content=info;
  floors.Children.Clear();
  foreach(var f in m.floors){
   var b=Tool(floors,f.n<0?"B1":f.n+"F",()=>{floor=f.n;o.auto=false;Build();});
   Active(b,floor==f.n);b.ToolTip="手动切层，右键设置可恢复自动切层";
  }
  dial.RenderTransform=new RotateTransform(Angle()+m.north-m.rotation);
  hint.Text=located?"已定位至 "+m.name+"  ·  "+(floor<0?"B1":floor+"F"):folder==""?"连接截图目录后，在游戏内截图即可更新位置。":"等待游戏内截图…";
  manual.Content=placing?"点击地图定位 · Esc 取消":"⊕   手动定位";
  Active(ruler,measuring);canvas.Cursor=dropping!=null||placing||measuring?Cursors.Cross:Cursors.Hand;
  all.Content=Enumerable.Range(0,keys.Length).Any(Enabled)?"全部隐藏":"全部显示";
  for(int i=0;i<rows.Length;i++){
   bool on=i==13?o.follow:i==14?o.color:Enabled(i);
   var row=new DockPanel();
   var track=new Border{CornerRadius=new CornerRadius(10),Width=32,Height=17,Background=on?Brushes.Cyan:Brushes.DimGray,Child=new System.Windows.Shapes.Ellipse{Fill=on?Brushes.Black:Brushes.LightGray,Width=13,Height=13,Margin=new Thickness(2),HorizontalAlignment=on?HorizontalAlignment.Right:HorizontalAlignment.Left}};
   DockPanel.SetDock(track,Dock.Right);row.Children.Add(track);
   if(o.look.counts&&i<keys.Length){var count=Txt((i==12?TaskLocations().Count:m.points.Count(x=>x.k==keys[i]&&(i!=11||x.stairFloor==floor)))+"   ",12,Brushes.DarkGray);DockPanel.SetDock(count,Dock.Right);row.Children.Add(count);}
   var icon=Txt(i<keys.Length?symbols[i]:"",17,on?(i>=8?RiskColor(i):Brushes.Cyan):Brushes.Gray);icon.Width=i<keys.Length?29:0;icon.FontFamily=new FontFamily("Segoe UI Symbol");if(i==11)row.Children.Add(new System.Windows.Shapes.Path{Data=StepPath(),Stretch=Stretch.Uniform,Width=15,Height=13,Margin=new Thickness(0,0,14,0),Stroke=icon.Foreground,StrokeThickness=1.6});else if(i==6)row.Children.Add(new System.Windows.Shapes.Path{Data=KeyIcon(),Stroke=icon.Foreground,StrokeThickness=1.6,Width=29,Height=17});else row.Children.Add(icon);
   row.Children.Add(Txt(i<keys.Length?labels[i]:i==13?"自动跟随":"彩色地图",o.look.font,on?Brushes.White:Brushes.Silver));
   rows[i].Height=o.look.row;rows[i].Padding=new Thickness(7,0,7,0);
   rows[i].Background=on?B("#172323"):B("#1c1c1c");rows[i].Content=row;
  }
 }
 void Toggle(){if(IsVisible)Hide();else{Show();PassClicks(pass);ScheduleTiles();}RefreshMaps();}
 void Restore(){if(host.WindowState==WindowState.Minimized)host.WindowState=WindowState.Normal;host.Activate();}
 void Active(Button b,bool on){b.Background=on?Brushes.Cyan:B("#232323");b.Foreground=on?Brushes.Black:Brushes.White;}
 Button Tool(Panel bar,string title,Action action){
  var btn=new Button{Content=title,Padding=new Thickness(10,0,10,0),Height=35,Margin=new Thickness(1),FontSize=13,Cursor=Cursors.Hand};
  Active(btn,false);
  btn.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Border Name='edge' BorderThickness='1' BorderBrush='#12ffffff' Background='{TemplateBinding Background}' CornerRadius='8' Padding='{TemplateBinding Padding}'><ContentPresenter VerticalAlignment='Center' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='edge' Property='BorderBrush' Value='Cyan'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='edge' Property='Opacity' Value='0.65'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
  btn.Click+=(sender,e)=>{action();if(!ending){RefreshMaps();Save();}};bar.Children.Add(btn);return btn;
 }
 void Maximize(){host.WindowState=host.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;}
 void Find(){
  var s=query.Text.Trim();var list=new ContextMenu{Background=B("#171717"),PlacementTarget=query,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,MaxHeight=350};
  foreach(var p in m.points.Where(x=>!string.IsNullOrEmpty(x.t)&&x.t.IndexOf(s,StringComparison.OrdinalIgnoreCase)>=0)){
   int i=Array.IndexOf(keys,p.k);
   Item(list,labels[i]+"   "+p.t,()=>{focus=p;SetLayer(i,true);mainCenter=m.XY(p);mainTip=p.area==null?null:p;mainAreaPin=mainCenter;mainZoom=3;floor=i==11?p.stairFloor:i>=8?1:GetFloor(p);if(i==11)o.auto=false;Build();});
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
  Tool(bar,"?",()=>MessageBox.Show(host,"选择地图并连接游戏截图目录，每次截图刷新位置。\n主窗口按 F8 切换穿透，P 切换浮窗，/ 搜索，Enter 查看结果。\n拖动平移，滚轮缩放。浮窗按住右键平移，主地图右键打开设置。","UT-TFM")).ToolTip="操作说明";
  Button gear=null;gear=Tool(bar,"⚙",()=>OpenPanel(gear));gear.ToolTip="设置";
  Tool(bar,"─",()=>host.WindowState=WindowState.Minimized).ToolTip="最小化";
  maxBtn=Tool(bar,"□",Maximize);maxBtn.ToolTip="最大化 / 还原";
  host.StateChanged+=(s,e)=>{maxBtn.Content=host.WindowState==WindowState.Maximized?"❐":"□";if(o.satellite)ScheduleTiles();};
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
  var side=new StackPanel{Margin=new Thickness(11)};
  var scroll=rail=new ScrollViewer{Content=side,Width=o.look.width,Background=B("#181818"),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};layout.Children.Add(scroll);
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
  all=Tool(heading,"",()=>{bool show=!Enumerable.Range(0,keys.Length).Any(Enabled);for(int i=0;i<keys.Length;i++)SetLayer(i,show);focus=null;});DockPanel.SetDock(all,Dock.Right);heading.Children.Add(Txt(" ◈   地图图层",16,Brushes.White));
  Button styleBtn=null;styleBtn=Tool(side,"外观  ·  布局与标记",()=>OpenPanel(styleBtn,4));styleBtn.Foreground=Brushes.Cyan;
  for(int i=0;i<rows.Length;i++){
   if(i==13){var pos=Txt(" ◎   我 的 位 置",16,Brushes.White);pos.Margin=new Thickness(0,18,0,10);side.Children.Add(pos);hint=Txt("",13,Brushes.Silver);side.Children.Add(hint);}
   int j=i;rows[i]=Tool(side,"",()=>{if(j==14){o.color=!o.color;Build();}else if(j==13){o.follow=!o.follow;if(o.follow&&located)mainCenter=center=player;}else{SetLayer(j,!Enabled(j));focus=null;}});
   rows[i].Height=o.look.row;rows[i].HorizontalContentAlignment=HorizontalAlignment.Stretch;rows[i].Background=Brushes.Transparent;
  }
  manual=Tool(side,"",()=>{dropping=null;measuring=false;marks.Clear();placing=!placing;});
  DarkScroll(scroll);CreateJournal(layout);
  var area=backdrop=new Grid{ClipToBounds=true};layout.Children.Add(area);
  var grid=new DrawingGroup();using(var dc=grid.Open()){
   dc.DrawRectangle(B("#191919"),new Pen(B("#282828"),1),new Rect(0,0,100,100));
   for(int i=0;i<6;i++){var path=Geometry.Parse("M0 50 Q25 27 50 50 T100 50");dc.PushTransform(new TranslateTransform(0,i*12-30));dc.DrawGeometry(null,new Pen(B("#202020"),1),path);dc.Pop();}
  }
  area.Background=pattern=new DrawingBrush(grid){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,130,130)};
  canvas=new MainView{owner=this,ClipToBounds=true};area.Children.Add(canvas);
  var tabs=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(10,10,53,0)};area.Children.Add(tabs);
  Tool(tabs,"◧",()=>scroll.Visibility=scroll.IsVisible?Visibility.Collapsed:Visibility.Visible).ToolTip="收起 / 展开侧栏";
  floors=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(8,0,0,0)};tabs.Children.Add(floors);
  satellite=Tool(tabs,"卫星图",ToggleSatellite);
  satellite.ToolTip="在线卫星底图 · 再次点击返回离线地图";
  satStatus=Txt("",12,Brushes.Cyan);satStatus.VerticalAlignment=VerticalAlignment.Top;satStatus.HorizontalAlignment=HorizontalAlignment.Left;
  satStatus.Margin=new Thickness(17,56,0,0);satStatus.Background=B("#dc141414");satStatus.Padding=new Thickness(6,3,6,3);satStatus.IsHitTestVisible=false;area.Children.Add(satStatus);
  Tool(tabs,"任务库",OpenCatalog);
  goalsButton=Tool(tabs,"任务",()=>{if(dropping!=null)dropping=null;else o.hideJournal=!o.hideJournal;});
  dial=Txt("N\n▲\n▽",16,Brushes.Cyan);dial.TextAlignment=TextAlignment.Center;dial.RenderTransformOrigin=new Point(.5,.5);dial.Margin=new Thickness(20);dial.VerticalAlignment=VerticalAlignment.Top;dial.HorizontalAlignment=HorizontalAlignment.Right;area.Children.Add(dial);
  var tools=new StackPanel{VerticalAlignment=VerticalAlignment.Bottom,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(16,16,16,38)};area.Children.Add(tools);
  Tool(tools,"⛶",Maximize).ToolTip="最大化 / 还原";
  Tool(tools,"▣",()=>{mainCenter=new Point(m.W/2,m.H/2);mainZoom=1;focus=null;}).ToolTip="全图";
  ruler=Tool(tools,"∕",()=>{dropping=null;placing=false;measuring=!measuring;marks.Clear();});ruler.ToolTip="测距 · 依次点击两点，Esc 退出";
  Tool(tools,"⊕",()=>{dropping=null;measuring=false;marks.Clear();if(located)mainCenter=player;else placing=true;}).ToolTip="我的位置";
  Tool(tools,"＋",()=>mainZoom=Math.Min(16,mainZoom*1.25)).ToolTip="放大";
  Tool(tools,"－",()=>{mainZoom=Math.Max(1,mainZoom/1.25);if(mainZoom==1)mainCenter=new Point(m.W/2,m.H/2);}).ToolTip="缩小";
  coords=Txt("Tarkov.dev  ·  Shebuka",12,Brushes.Cyan);coords.Margin=new Thickness(165,0,0,10);coords.VerticalAlignment=VerticalAlignment.Bottom;coords.IsHitTestVisible=false;area.Children.Add(coords);
  canvas.MouseMove+=(s,e)=>{var p=World(e.GetPosition(canvas));
   double x=m.rotation==90?m.bounds[0][0]-p.Y:m.rotation==270?m.bounds[1][0]+p.Y:m.bounds[0][0]-p.X;
   double z=m.rotation==90?m.bounds[1][1]-p.X:m.rotation==270?m.bounds[0][1]+p.X:m.bounds[0][1]+p.Y;
   coords.Text=String.Format("X  {0:F1}    Z  {1:F1}      /      {2:F1}×        ·    Tarkov.dev  /  Shebuka",x,z,mainZoom);};
  Point initial=new Point(),basePoint=new Point();
  bool draggedPin=false;
  canvas.MouseLeftButtonDown+=(s,e)=>{
   if(dropping!=null){
    var target=World(e.GetPosition(canvas));if(target.X<0||target.X>m.W||target.Y<0||target.Y>m.H)return;
    dropping.x=target.X;dropping.y=target.Y;dropping.level=floor;dropping.pinned=true;dropping=null;Save();RefreshMaps();return;
   }
   if(measuring){if(marks.Count==2)marks.Clear();marks.Add(World(e.GetPosition(canvas)));canvas.InvalidateVisual();return;}if(placing){player=World(e.GetPosition(canvas));located=true;placing=false;yaw=0;if(o.follow)center=player;RefreshMaps();return;}Keyboard.ClearFocus();draggedPin=false;initial=e.GetPosition(canvas);basePoint=mainCenter;canvas.CaptureMouse();};
  canvas.MouseLeftButtonUp+=(s,e)=>{if(!canvas.IsMouseCaptured)return;var pt=e.GetPosition(canvas);canvas.ReleaseMouseCapture();if(!draggedPin&&(pt-initial).Length<4)ChoosePin(true,pt);};
  canvas.MouseMove+=(s,e)=>{if(canvas.IsMouseCaptured&&mainScale>0){if(!draggedPin&&(e.GetPosition(canvas)-initial).Length<4)return;draggedPin=true;var p=basePoint-Unturn(e.GetPosition(canvas)-initial)/mainScale;mainCenter=new Point(Math.Max(0,Math.Min(m.W,p.X)),Math.Max(0,Math.Min(m.H,p.Y)));canvas.InvalidateVisual();}};
  canvas.MouseWheel+=(s,e)=>{double old=mainZoom;mainZoom=Math.Min(16,Math.Max(1,old*Math.Pow(1.25,Math.Sign(e.Delta))));var v=e.GetPosition(canvas)-new Point(canvas.ActualWidth/2,canvas.ActualHeight/2);mainCenter+=Unturn(v)*((1-old/mainZoom)/mainScale);if(mainZoom==1)mainCenter=new Point(m.W/2,m.H/2);canvas.InvalidateVisual();};
  canvas.MouseRightButtonUp+=(s,e)=>Menu();
  host.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.F8&&!e.IsRepeat){PassClicks(!pass);e.Handled=true;return;}if(e.Key==Key.Escape){mainTip=miniTip=null;dropping=null;placing=measuring=false;marks.Clear();Keyboard.ClearFocus();RefreshMaps();}if(query.IsKeyboardFocused||findTask.IsKeyboardFocused)return;if(e.Key==Key.OemQuestion){query.Focus();e.Handled=true;}if(e.Key==Key.P&&!e.IsRepeat){Toggle();e.Handled=true;}};
  host.Closed+=(s,e)=>{ending=true;Dismiss();pulses.Stop();timer.Stop();if(tray!=null){tray.Dispose();Save();}if(IsVisible)Hide();};
  RefreshMaps();
 }
 bool PanOverlay(Point origin,Vector delta,bool moved){
  if(scale<=0||(!moved&&delta.Length<3))return moved;
  if(o.follow&&!located)o.zoom=1;
  o.follow=false;
  var p=origin-Unturn(delta)/scale;
  center=new Point(Math.Max(0,Math.Min(m.W,p.X)),Math.Max(0,Math.Min(m.H,p.Y)));
  InvalidateVisual();return true;
 }
 void AttachOverlayInput(){
 Point start=new Point(),origin=new Point();double startW=0,startH=0;
 MouseButton? panButton=null;
 bool moved=false;
 MouseRightButtonDown+=(s,e)=>{
  e.Handled=true;
  if(resizing||panButton.HasValue||e.LeftButton==MouseButtonState.Pressed)return;
  start=e.GetPosition(this);origin=center;
  if(CaptureMouse())panButton=MouseButton.Right;
 };
 MouseRightButtonUp+=(s,e)=>{e.Handled=true;if(panButton==MouseButton.Right)ReleaseMouseCapture();};

 MouseEnter+=(s,e)=>InvalidateVisual();MouseLeave+=(s,e)=>InvalidateVisual();
 LostMouseCapture+=(s,e)=>{panButton=null;Cursor=Cursors.Arrow;if(resizing||moved){resizing=moved=false;Save();RefreshMaps();}};
 MouseLeftButtonDown+=(s,e)=>{if(panButton.HasValue)return;if(AtGrip(e.GetPosition(this))){resizing=true;start=e.GetPosition(this);startW=Width;startH=Height;CaptureMouse();return;}if(Keyboard.Modifiers!=ModifierKeys.Shift){var at=e.GetPosition(this);double oldLeft=Left,oldTop=Top;
 if(!o.locked){DragMove();Save();}
 if(Math.Abs(oldLeft-Left)<4&&Math.Abs(oldTop-Top)<4)ChoosePin(false,at);return;}start=e.GetPosition(this);origin=center;if(CaptureMouse())panButton=MouseButton.Left;};
 MouseMove+=(s,e)=>{Cursor=panButton.HasValue?Cursors.SizeAll:resizing||AtGrip(e.GetPosition(this))?Cursors.SizeNWSE:Cursors.Arrow;
 if(resizing){var diff=e.GetPosition(this)-start;SetSize((int)(startW+(o.round?(diff.X+diff.Y)/1.68:diff.X)),(int)(startH+diff.Y));return;}
 if(!panButton.HasValue||!IsMouseCaptured)return;
 if((panButton==MouseButton.Right?e.RightButton:e.LeftButton)!=MouseButtonState.Pressed){ReleaseMouseCapture();return;}
 moved=PanOverlay(origin,e.GetPosition(this)-start,moved);
 };
 MouseLeftButtonUp+=(s,e)=>{if(resizing||panButton==MouseButton.Left)ReleaseMouseCapture();};
  MouseWheel+=(s,e)=>{if(panButton.HasValue||resizing)return;if(!located&&o.follow){o.follow=false;o.zoom=1;}o.zoom=Math.Max(1,Math.Min(16,o.zoom+Math.Sign(e.Delta)*.5));RefreshMaps();Save();};

 }
 Overlay(bool test){
 WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;ResizeMode=ResizeMode.NoResize;Topmost=true;Title="UT-TFM";
 pulses.Tick+=(s,e)=>TickPins();AttachOverlayInput();if(test)return;
 try{o=json.Deserialize<Options>(File.ReadAllText(file))??new Options();}catch{}
 o.diameter=Limit(o.diameter==0?o.w:o.diameter,160,2160);
 o.look=o.look??new Appearance();o.look.Normalize();o.opacity=Math.Max(.05,Math.Min(1,o.opacity));o.goals=o.goals??new List<Goal>();o.mode=Limit(o.mode,0,2);o.angle=Limit(o.angle,0,359);o.w=Limit(o.w,160,3840);o.h=Limit(o.h,120,2160);o.shade=Limit(o.shade,0,100);o.map=Limit(o.map,0,maps.Length-1);
 Left=Math.Max(0,Math.Min(SystemParameters.WorkArea.Width-100,o.left));Top=Math.Max(0,Math.Min(SystemParameters.WorkArea.Height-100,o.top));
 Resize();SelectMap(o.map);
 tray=new F.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),Text="UT-TFM · 右键设置",Visible=true};
 tray.MouseClick+=(s,e)=>{if(e.Button==F.MouseButtons.Left)Restore();else Menu();};
 ShowInTaskbar=false;ShowActivated=false;Closing+=(s,e)=>{if(!ending){e.Cancel=true;Hide();RefreshMaps();}};
 timer.Interval=TimeSpan.FromSeconds(1);timer.Tick+=(s,e)=>Scan();timer.Start();
 CreateHost();
 int logTicks=0;timer.Tick+=(s,e)=>{if(++logTicks%5==0)ReadFeed();};
 host.ContentRendered+=(s,e)=>{CheckCatalog(false);ReadFeed();};
 }
 [STAThread]public static void Main(string[] args){
 System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
 CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
 maps=json.Deserialize<Map[]>(Read("maps.json"));ReadRisks();IndexSteps();LoadDB();
 if(args.Length>0&&args[0]=="--test"){
 var win=new Overlay(true);int n=0;
 foreach(var levelMap in maps){
  var entries=levelMap.points.Where(p=>p.k=="stairs").ToArray();
  if(entries.Any(p=>!levelMap.floors.Any(f=>f.n==p.stairFloor)))throw new Exception("invalid staircase floor");
  Console.WriteLine("Steps "+levelMap.title+" "+entries.Length+" OK");
 }
 win.SelectMap(0);
 var stairView=new DrawingVisual();using(var ctx=stairView.RenderOpen())win.Paint(ctx,1200,800,true);
 if(!win.mainHits.Any(t=>t.spot.k=="stairs"))throw new Exception("stairs missing");
 win.SetLayer(11,false);using(var ctx=stairView.RenderOpen())win.Paint(ctx,1200,800,true);
 if(win.mainHits.Any(t=>t.spot.k=="stairs"))throw new Exception("stairs visible");
 win.SetLayer(11,true);win.mainHits.Clear();
 if(current.meta==null)throw new Exception("missing snapshot metadata");
 var baseSync=syncJson.Serialize(current.meta);
 var same=FetchLatest(current,(key,max)=>key=="sync.json"?baseSync:null);
 if(same.hash!=current.hash)throw new Exception("metadata");
 bool badHash=false;
 try{FetchLatest(current,(key,max)=>key=="sync.json"?baseSync.Replace(current.hash,new string('a',64)):"broken");}catch(InvalidDataException){badHash=true;}
 if(!badHash)throw new Exception("checksum");
 string testFile=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".json");
 try{AtomicSave(testFile,current);same.paused=true;AtomicSave(testFile,same);if(!ReadSnapshot(testFile).paused)throw new Exception("rollback pause");}
 finally{if(File.Exists(testFile))File.Delete(testFile);}
 Console.WriteLine("Sync metadata, checksum rejection and rollback OK");
 win.TestTiles();
 win.SelectMap(0);
 var sample=catalog.tasks.First(t=>t.pins.Any(pt=>PinMap(pt)>=0));
 var chosenPin=sample.pins.First(pt=>PinMap(pt)>=0);
 var tracked=win.ImportGoal(sample,chosenPin);
 if(!tracked.pinned||win.ImportGoal(sample,chosenPin)!=tracked||win.o.goals.Count!=1)throw new Exception("task duplicate");
 if(json.Deserialize<Options>(json.Serialize(win.o)).goals[0].questId!=sample.id)throw new Exception("task id");
 win.o.goals.Clear();win.SelectMap(0);
 Console.WriteLine("Task catalog "+catalog.tasks.Length+" rows, "+catalog.tasks.Sum(t=>t.pins.Count(pt=>PinMap(pt)>=0))+" usable pins OK");
 int covered=0;
 foreach(var original in json.Deserialize<RiskMap[]>(Read("hazards.json"))){
  var atlas=maps.First(mm=>mm.id==original.id);
  foreach(var pt in original.points.Where(pp=>pp.k=="marksman")){
   var block=atlas.points.Single(pp=>pp.k=="marksman"&&pp.zone==pt.zone);
   if(!block.area.FillContains(atlas.XY(pt)))throw new Exception("missing spawn");
   covered++;
  }
 }
 win.SelectMap(Array.FindIndex(maps,mm=>mm.id=="streets-of-tarkov"));
 win.mainViewMatrix=Matrix.Identity;
 var stilo=win.m.points.Single(pp=>pp.zone=="ZoneSnipeStilo");
 win.ChoosePin(true,win.m.XY(stilo));
 if(win.mainTip!=stilo)throw new Exception("overlap hit");
 Console.WriteLine("Spawn blocks "+covered+" points and overlap OK");
 win.SelectMap(0);var mine=win.m.points.First(p=>p.k=="mine");
 if(!mine.area.FillContains(win.m.XY(mine)))throw new Exception("mine outline");
 win.mainViewMatrix=Matrix.Identity;win.ChoosePin(true,win.m.XY(mine));
 if(win.mainTip==null||win.mainTip.area==null)throw new Exception("zone click");
 win.SetLayer(8,false);if(win.Enabled(8)||win.mainTip!=null)throw new Exception("zone visibility");
 win.SetLayer(8,true);win.SelectMap(0);
 foreach(var k in new[]{"mine","boundary","marksman"})Console.WriteLine("Risk "+k+" "+maps.Sum(mm=>mm.points.Count(pp=>pp.k==k))+" OK");
 if(args.Contains("--satellite")){
  foreach(var map in maps){
   win.SelectMap(Array.IndexOf(maps,map));var src=win.CurrentSource();if(src==null)continue;
   var tileStart=src.Origin(map);double step=src.size/(src.factor*8);
   int x=(int)Math.Floor((map.W*.5-tileStart.X)/step),y=(int)Math.Floor((map.H*.5-tileStart.Y)/step);
   var uri=src.root+"3/"+x+"/"+y+".png";
   try{var img=DownloadTile(uri);Console.WriteLine("Satellite "+map.title+" "+img.Width+" OK");}
   catch(Exception ex){Console.WriteLine("Satellite "+map.title+" "+ex.Message);}
  }
  return;
 }
 foreach(bool color in new[]{false,true})for(int i=0;i<maps.Length;i++){win.o.color=color;win.SelectMap(i);foreach(var f in win.m.floors){win.floor=f.n;win.Build();if(win.scene.Bounds.IsEmpty)throw new Exception("empty");n++;}foreach(var p in win.m.points)win.GetFloor(p);}
 win.SelectMap(0);if(!win.Locate("test_200, 7, 150_0, 0, 0, 1_8.png")||win.floor!=3)throw new Exception("position");
 win.SelectMap(0);foreach(bool round in new[]{true,false}){win.o.round=round;var dv=new DrawingVisual();using(var dc=dv.RenderOpen())win.Paint(dc,400,400);var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap(400,400,96,96,PixelFormats.Pbgra32);bmp.Render(dv);var data=new byte[640000];bmp.CopyPixels(data,1600,0);Console.WriteLine("Circle="+round+" corner="+data[3]+" center="+data[320803]);if((round&&data[3]!=0)||data[320803]<100)throw new Exception("alpha");}Console.WriteLine(n+" layers OK");
 win.o.diameter=420;win.Resize();win.CreateHost();
 win.host.ShowInTaskbar=false;win.host.ShowActivated=false;win.host.Opacity=0;
 win.ShowInTaskbar=false;win.ShowActivated=false;win.Opacity=0;
 win.o.color=false;win.Build();win.host.Show();win.timer.Start();win.host.UpdateLayout();
 win.SelectMap(PinMap(chosenPin));win.o.showTasks=true;
 using(var dc=new DrawingVisual().RenderOpen())win.DrawTasks(dc,Matrix.Identity,win.m.W,win.m.H,true);
 var badge=win.mainTasks.First();win.ChoosePin(true,badge.at);win.SetLayer(12,false);win.SelectMap(0);
 win.OpenCatalog();
 var testGoal=win.ImportGoal(sample,null);win.RefreshMaps();
 if(!win.pending.Content.ToString().EndsWith("1"))throw new Exception("journal count");
 win.findTask.Text="no-quest-matches-this";win.findTask.Clear();win.expanded=true;win.RefreshMaps();
 testGoal.done=true;win.past=true;win.RefreshMaps();
 if(!win.finished.Content.ToString().EndsWith("1"))throw new Exception("journal done");
 win.o.goals.Clear();win.past=win.expanded=false;win.RefreshMaps();Console.WriteLine("Task journal OK");win.TestLogs();
 if(win.host.WindowStyle!=WindowStyle.None||win.rows.Length!=15)throw new Exception("chrome");
 if(args.Contains("--preview")){
 var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap(920,594,64,64,PixelFormats.Pbgra32);
 bmp.Render((Visual)win.host.Content);var enc=new System.Windows.Media.Imaging.PngBitmapEncoder();enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));using(var stream=File.Create("preview.png"))enc.Save(stream);}
 win.o.round=true;win.SetSize(387,387);
 win.o.round=false;win.SetSize(563,296);
 win.o.round=true;win.Resize();if(win.Width!=387||win.Height!=387||win.o.h!=296||win.o.w!=563)throw new Exception("sizes");
 var saved=json.Deserialize<Options>(json.Serialize(win.o));if(saved.diameter!=387||saved.w!=563||saved.h!=296)throw new Exception("preferences");
 win.SetSize(10,10);if(win.Width!=160)throw new Exception("limits");win.SetSize(387,387);
 win.panel=new System.Windows.Controls.Primitives.Popup();
 var checkpoint=win.m.points.First(p=>p.k=="pmc"&&p.t=="RUAF路障");
 if(PinTitle(checkpoint)!="RUAF路障撤离点")throw new Exception("pin label");
 win.SetLayer(2,true);
 if(!win.pulses.IsEnabled||win.until[2]<=win.clock.ElapsedMilliseconds)throw new Exception("flash");
 win.mainHits.Clear();var markPt=new Point(25,25);
 win.mainHits.Add(new Hit(checkpoint,new Rect(15,15,20,20),markPt));
 var other=win.m.points.First(p=>p.k=="scav"&&p.t==checkpoint.t);
 win.mainHits.Add(new Hit(other,new Rect(15,15,20,20),markPt));
 win.ChoosePin(true,markPt);if(win.mainTip!=checkpoint)throw new Exception("pin click");
 win.ChoosePin(true,markPt);if(win.mainTip!=other)throw new Exception("stacked pins");
 win.SetLayer(2,false);if(win.mainTip!=null||win.until[2]!=0)throw new Exception("hide");
 win.mainHits.Clear();
 win.o.goals.Add(new Goal{name="Test",map=0,pinned=true,level=1,x=50,y=70});
 if(json.Deserialize<Options>(json.Serialize(win.o)).goals[0].y!=70)throw new Exception("task persistence");
 for(int a=0;a<360;a++){
  win.o.angle=a;var v=new Vector(15,-24);var rm=Matrix.Identity;rm.Rotate(a);
  if((win.Unturn(rm.Transform(v))-v).Length>.0001)throw new Exception("inverse rotation");
 }
 win.o.angle=0;
 for(int i=4;i>=0;i--){win.page=i;win.PanelBody();}
 win.Preset(2);if(win.rail.Width!=340||json.Deserialize<Options>(json.Serialize(win.o)).look.font!=17)throw new Exception("appearance");
 win.Preset(1);if(win.card.Height!=54)throw new Exception("compact");
 win.o.showTasks=true;win.o.look.mini=false;
 using(var dc=new DrawingVisual().RenderOpen())win.DrawTasks(dc,Matrix.Identity,1200,800,false);
 if(win.miniTasks.Count!=0)throw new Exception("mini visibility");
 win.Preset(0);win.o.showTasks=false;Console.WriteLine("Appearance presets and persistence OK");
 var ui=(FrameworkElement)win.panel.Child;ui.Measure(new Size(360,700));ui.Arrange(new Rect(ui.DesiredSize));ui.UpdateLayout();
 if(args.Contains("--preview")){
 var shot=new System.Windows.Media.Imaging.RenderTargetBitmap(352,(int)ui.ActualHeight,96,96,PixelFormats.Pbgra32);
 shot.Render(ui);var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(shot));using(var stream=File.Create("settings.png"))png.Save(stream);}
 win.panel.AllowsTransparency=true;win.panel.StaysOpen=false;win.panel.Opacity=0;win.panel.IsOpen=true;win.page=1;win.PanelBody();if(!win.panel.IsOpen)throw new Exception("tab");win.Dismiss();
 win.o.round=false;win.Resize();if(win.Height!=296||win.Width!=563)throw new Exception("restore dimensions");
 win.o.rim=true;win.o.shade=35;
 Console.WriteLine("Settings and independent sizing OK");
 win.Maximize();if(win.host.WindowState!=WindowState.Maximized)throw new Exception("maximize");
 win.Maximize();if(win.host.WindowState!=WindowState.Normal)throw new Exception("restore");
 foreach(var map in maps)win.SelectMap(Array.IndexOf(maps,map));win.SelectMap(0);
 if(win.IsVisible||!win.host.IsVisible)throw new Exception("startup");
 win.Toggle();win.host.WindowState=WindowState.Minimized;
 win.PassClicks(true);if(!win.pass)throw new Exception("pass through");
 win.PassClicks(false);if(win.pass)throw new Exception("input restore");
 win.scale=2;win.o.follow=true;win.located=false;var origin=win.center;
 if(win.PanOverlay(origin,new Vector(1,1),false)||!win.o.follow)throw new Exception("click");
 if(!win.PanOverlay(origin,new Vector(20,-10),false)||win.center!=origin-new Vector(10,-5)||win.o.follow||win.o.zoom!=1)throw new Exception("pan");
 win.o.follow=true;
 Console.WriteLine("Overlay pan OK");
 if(!win.AtGrip(win.Grip(win.ActualWidth,win.ActualHeight)))throw new Exception("grip");win.o.locked=true;if(win.AtGrip(win.Grip(win.ActualWidth,win.ActualHeight)))throw new Exception("lock");if(!win.IsVisible||!win.Topmost)throw new Exception("minimized");
 win.Toggle();
 if(win.IsVisible||!win.timer.IsEnabled||!win.Locate("test_215, 3, 145_0, 0, 0, 1_8.png"))throw new Exception("hidden tracking");
 win.Toggle();if(!win.IsVisible||win.floor!=2)throw new Exception("reopen");
 win.Toggle();win.timer.Stop();win.host.Close();Console.WriteLine("Main window and optional overlay OK");return;}
 var app=new Application();var overlay=new Overlay(false);app.MainWindow=overlay.host;app.ShutdownMode=ShutdownMode.OnMainWindowClose;app.Run(overlay.host);}
}

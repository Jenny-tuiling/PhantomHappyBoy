using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;

// Physical desktop pixels. Never derive viewport sizes from WinForms' logical DPI units.
public class PartyDisplay {
    public string Device {get;set;}
    public int X {get;set;} public int Y {get;set;}
    public int Width {get;set;} public int Height {get;set;}
    public bool Primary {get;set;}
    public Rectangle Bounds {get{return new Rectangle(X,Y,Width,Height);}}
    public override string ToString(){return Device.Replace(@"\\.\","")+" · "+Width+" × "+Height+(Primary?" · 主屏":"");}
}
public class PartyScreenSeat {
    public string Device {get;set;}
}
public class PartyScreenConfig {
    public int Version {get;set;}
    public PartyDisplay[] Displays {get;set;}
    public PartyScreenSeat[] Players {get;set;}
    public static PartyScreenConfig Default(PartyDisplay[] screens){
        return new PartyScreenConfig{Version=1,Displays=screens,Players=Enumerable.Range(0,4).Select(i=>new PartyScreenSeat{Device=i<screens.Length?screens[i].Device:""}).ToArray()};
    }
    public static bool SameTopology(PartyDisplay[] a,PartyDisplay[] b){
        return a!=null && b!=null && a.Length==b.Length && a.All(x=>x!=null && b.Any(y=>y!=null && y.Device==x.Device && y.Bounds==x.Bounds));
    }
    public string Validate(PartyDisplay[] screens,int count,out Rectangle[] areas,out Rectangle union){
        areas=new Rectangle[0];union=Rectangle.Empty;
        if(Version!=1 || Players==null || Players.Length!=4 || Players.Any(p=>p==null))return "校准文件格式不正确，请恢复默认。";
        if(count<1 || count>4)return "请选择 1～4 位玩家。";
        if(!SameTopology(Displays,screens))return "屏幕连接、位置或分辨率已改变，请刷新屏幕后重新校准。";
        var selected=new List<Rectangle>();var used=new HashSet<string>();
        for(int i=0;i<count;i++){
            var p=Players[i];var d=screens.FirstOrDefault(s=>s.Device==p.Device);
            if(d==null)return "请为玩家 "+(i+1)+" 选择已连接的屏幕。";
            if(!used.Add(p.Device))return "每位玩家必须选择不同的屏幕。";
            if(d.Width<320 || d.Height<240)return "玩家 "+(i+1)+" 的屏幕分辨率过低，暂不支持自动适配。";
            var r=d.Bounds;
            if(selected.Any(x=>x.IntersectsWith(r)))return "显示区域重叠，请在 Windows 显示设置中检查屏幕排列。";
            selected.Add(r);union=selected.Count==1?r:Rectangle.Union(union,r);
        }
        if(union.Width>16384 || union.Height>16384)return "总画布超过 16384 像素，请在 Windows 中降低分辨率或调整屏幕排列。";
        areas=selected.ToArray();return "";
    }
    public string Protocol(PartyDisplay[] screens,int count){
        Rectangle[] areas;Rectangle canvas;var error=Validate(screens,count,out areas,out canvas);
        if(error!="")throw new InvalidOperationException(error);
        var lines=new List<string>{"PBZSCREENS1 "+count};
        for(int i=0;i<count;i++){
            var d=screens.Single(s=>s.Device==Players[i].Device);var a=areas[i];
            lines.Add(string.Join(" ",new[]{d.X,d.Y,d.Width,d.Height,a.X,a.Y,a.Width,a.Height}.Select(x=>x.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        }
        return string.Join("\n",lines)+"\n";
    }
    public static void Save(string path,PartyScreenConfig value){
        string tmp=path+".tmp";File.WriteAllText(tmp,new JavaScriptSerializer().Serialize(value),new System.Text.UTF8Encoding(false));
        if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
    }
}
static class PartyDisplays {
    [StructLayout(LayoutKind.Sequential)]struct Rect {public int L,T,R,B;}
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct Info {public int Size;public Rect Monitor,Work;public int Flags;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string Device;}
    delegate bool Visit(IntPtr monitor,IntPtr dc,IntPtr rect,IntPtr data);
    [DllImport("user32.dll")]static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr rect,Visit visitor,IntPtr data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetMonitorInfo(IntPtr monitor,ref Info info);
    [DllImport("user32.dll")]internal static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    public static PartyDisplay[] Read(){
        var list=new List<PartyDisplay>();IntPtr previous=SetThreadDpiAwarenessContext(new IntPtr(-4));
        try{EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,(m,d,r,p)=>{var i=new Info{Size=Marshal.SizeOf(typeof(Info))};if(GetMonitorInfo(m,ref i))list.Add(new PartyDisplay{Device=i.Device,X=i.Monitor.L,Y=i.Monitor.T,Width=i.Monitor.R-i.Monitor.L,Height=i.Monitor.B-i.Monitor.T,Primary=(i.Flags&1)!=0});return true;},IntPtr.Zero);}
        finally{if(previous!=IntPtr.Zero)SetThreadDpiAwarenessContext(previous);}
        return list.OrderBy(d=>d.X).ThenBy(d=>d.Y).ToArray();
    }
}
class PartyScreenDiagram : Control {
    internal PartyDisplay[] Displays=new PartyDisplay[0];
    internal PartyScreenConfig Config;
    internal int Count=4;
    internal static readonly Color[] Colors={Color.FromArgb(94,186,233),Color.FromArgb(87,198,163),Color.FromArgb(235,183,95),Color.FromArgb(184,148,228)};
    public PartyScreenDiagram(){DoubleBuffered=true;Height=116;Dock=DockStyle.Top;}
    protected override void OnPaint(PaintEventArgs e){
        if(Displays.Length==0)return;
        var all=Displays.Select(d=>d.Bounds).Aggregate(Rectangle.Union);
        float scale=Math.Min((Width-32f)/all.Width,(Height-28f)/all.Height);float ox=(Width-all.Width*scale)/2,oy=(Height-all.Height*scale)/2;
        for(int i=0;i<Displays.Length;i++){
            var d=Displays[i];var r=new RectangleF(ox+(d.X-all.X)*scale,oy+(d.Y-all.Y)*scale,d.Width*scale,d.Height*scale);
            int player=Config==null?-1:Array.FindIndex(Config.Players,p=>p.Device==d.Device);
            Color color=player>=0 && player<Count?Colors[player]:Color.SlateGray;
            using(var b=new SolidBrush(Color.FromArgb(35,43,57)))e.Graphics.FillRectangle(b,r);
            using(var p=new Pen(color,2))e.Graphics.DrawRectangle(p,r.X,r.Y,r.Width,r.Height);
            string text="屏幕 "+(i+1)+(player>=0 && player<Count?" · 玩家 "+(player+1):" · 未使用")+"\n"+d.Width+" × "+d.Height;
            using(var b=new SolidBrush(color))using(var f=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})e.Graphics.DrawString(text,Font,b,r,f);
        }
    }
}
class PartyScreenOverlay : Form {
    readonly string caption;readonly Color accent;
    public PartyScreenOverlay(Rectangle area,string text,Color color){
        caption=text;accent=color;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
        ShowInTaskbar=false;TopMost=true;BackColor=Color.Fuchsia;TransparencyKey=Color.Fuchsia;Bounds=area;
    }
    protected override bool ShowWithoutActivation{get{return true;}}
    protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x20|0x80;return p;}}
    protected override void OnPaint(PaintEventArgs e){
        using(var pen=new Pen(accent,12))e.Graphics.DrawRectangle(pen,6,6,ClientSize.Width-12,ClientSize.Height-12);
        var r=new Rectangle((ClientSize.Width-420)/2,(ClientSize.Height-120)/2,420,120);
        using(var b=new SolidBrush(Color.FromArgb(22,27,36)))e.Graphics.FillRectangle(b,r);
        using(var b=new SolidBrush(accent))using(var font=new Font("Microsoft YaHei UI",24,FontStyle.Bold))using(var f=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})e.Graphics.DrawString(caption,font,b,r,f);
    }
}
partial class FourPlayerSetup {
    PartyDisplay[] calibrationDisplays;
    PartyScreenConfig screenDraft;
    PartyScreenDiagram screenDiagram;
    ComboBox[] screenPicks=new ComboBox[4];
    Label screenStatus;
    bool loadingScreens;
    string ScreenConfigPath{get{return Path.Combine(Mod,"screen_calibration.json");}}
    readonly List<Form> screenOverlays=new List<Form>();
    Timer screenOverlayTimer;
    TabPage BuildScreenCalibrationPage(){
        var page=new TabPage("屏幕校准"){BackColor=BackColor,ForeColor=ForeColor,AutoScroll=true};
        var content=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,ColumnCount=1,Padding=new Padding(18,12,18,18)};
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));page.Controls.Add(content);
        content.Controls.Add(new Label{Text="每位玩家，一块屏幕",AutoSize=true,Font=new Font(Font.FontFamily,17,FontStyle.Bold),Margin=new Padding(0,0,0,6)});
        content.Controls.Add(new Label{Text="布局预览：当前可以识别屏幕、预览边界和保存草稿；尚未应用到游戏分屏。",AutoSize=true,ForeColor=Color.Khaki,Margin=new Padding(0,0,0,6)});
        content.Controls.Add(new Label{Text="只需选择每位玩家使用的屏幕。系统自动读取尺寸和位置，预览区域铺满对应屏幕，无需手动调整。",AutoSize=true,ForeColor=Color.Silver,Margin=new Padding(0,0,0,4)});
        var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,WrapContents=true,Margin=Padding.Empty};
        Action<string,Action> add=(text,act)=>{var b=new Button{Text=text,AutoSize=true,MinimumSize=new Size(122,36),Margin=new Padding(0,6,10,6)};b.Click+=(s,e)=>{try{act();}catch(Exception ex){screenStatus.Text=ex.Message;}};actions.Controls.Add(b);};
        add("识别屏幕",()=>ShowScreenPreview(false));add("预览玩家边界",()=>ShowScreenPreview(true));
        add("刷新屏幕",()=>{if(ScreenEditAllowed()){ReloadScreenDraft(false);screenStatus.Text="已重新读取屏幕，请核对玩家分配。";}});
        add("恢复默认",()=>{if(ScreenEditAllowed()){screenDraft=PartyScreenConfig.Default(calibrationDisplays);FillScreenControls();screenStatus.Text="已恢复从左到右的默认分配，请保存。";}});
        add("保存校准草稿",SaveScreenCalibration);
        content.Controls.Add(actions);
        screenDiagram=new PartyScreenDiagram();content.Controls.Add(screenDiagram);
        var table=new TableLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,ColumnCount=2,Margin=new Padding(0,6,0,6)};
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,80));table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        string[] headings={"玩家","目标屏幕 · 自动匹配整屏区域"};
        for(int c=0;c<2;c++)table.Controls.Add(new Label{Text=headings[c],AutoSize=true,Margin=new Padding(3,6,3,10)},c,0);
        for(int i=0;i<4;i++){
            table.Controls.Add(new Label{Text="玩家 "+(i+1),AutoSize=true,ForeColor=PartyScreenDiagram.Colors[i],Margin=new Padding(3,10,3,8)},0,i+1);
            var pick=new ComboBox{Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDownList,Margin=new Padding(3,6,8,8)};screenPicks[i]=pick;
            pick.SelectedIndexChanged+=(s,e)=>ScreenDraftChanged();table.Controls.Add(pick,1,i+1);
        }
        content.Controls.Add(table);
        screenStatus=new Label{AutoSize=true,MaximumSize=new Size(980,0),ForeColor=Color.MediumAquamarine,Margin=new Padding(0,6,0,10)};content.Controls.Add(screenStatus);
        content.Controls.Add(new Label{Text="无法适配的布局会提示具体原因，无需尝试填写像素或边距。\n屏幕分配不改变手柄绑定与断线重连。",AutoSize=true,ForeColor=Color.Silver});
        ReloadScreenDraft(true);
        fourMode.CheckedChanged+=(s,e)=>UpdateScreenSummary();playerCount.SelectedIndexChanged+=(s,e)=>UpdateScreenSummary();
        FormClosed+=(s,e)=>CloseScreenOverlays();
        return page;
    }
    bool ScreenEditAllowed(){if(Busy || observerOnly){screenStatus.Text="请退出游戏后保存校准；当前游戏布局保持不变。";return false;}return true;}
    void ReloadScreenDraft(bool initial){
        calibrationDisplays=PartyDisplays.Read();screenDraft=PartyScreenConfig.Default(calibrationDisplays);
        if(initial && !Preview && File.Exists(ScreenConfigPath))try{
            var c=new JavaScriptSerializer().Deserialize<PartyScreenConfig>(File.ReadAllText(ScreenConfigPath));
            if(c!=null && c.Version==1 && c.Players!=null && c.Players.Length==4 && c.Players.All(p=>p!=null))screenDraft=c;
        }catch(Exception ex){screenStatus.Text="旧校准无法读取："+ex.Message;}
        FillScreenControls();
    }
    void FillScreenControls(){
        loadingScreens=true;
        for(int i=0;i<4;i++){
            var p=screenDraft.Players[i];screenPicks[i].Items.Clear();screenPicks[i].Items.Add("请选择屏幕");screenPicks[i].Items.AddRange(calibrationDisplays.Cast<object>().ToArray());
            screenPicks[i].SelectedIndex=Array.FindIndex(calibrationDisplays,d=>d.Device==p.Device)+1;
        }
        loadingScreens=false;UpdateScreenSummary();
    }
    void ScreenDraftChanged(){
        if(loadingScreens)return;
        for(int i=0;i<4;i++)screenDraft.Players[i]=new PartyScreenSeat{Device=screenPicks[i].SelectedIndex>0?calibrationDisplays[screenPicks[i].SelectedIndex-1].Device:""};
        UpdateScreenSummary();
    }
    void UpdateScreenSummary(){
        if(screenDiagram==null || screenDraft==null)return;
        int count=SelectedPlayers;screenDiagram.Displays=calibrationDisplays;screenDiagram.Config=screenDraft;screenDiagram.Count=count;screenDiagram.Invalidate();
        for(int i=0;i<4;i++)screenPicks[i].Enabled=i<count;
        Rectangle[] areas;Rectangle canvas;string error=screenDraft.Validate(calibrationDisplays,count,out areas,out canvas);
        screenStatus.ForeColor=error==""?Color.MediumAquamarine:Color.Khaki;
        screenStatus.Text=error!=""?error:"本次 "+count+" 人 · 总画布 "+canvas.Width+" × "+canvas.Height+"（"+((long)canvas.Width*canvas.Height/1000000.0).ToString("0.0")+" 百万像素）· 更改后请保存";
    }
    void SaveScreenCalibration(){
        if(Preview){screenStatus.Text="预览模式，不保存配置。";return;}if(!ScreenEditAllowed())return;
        try{Rectangle[] areas;Rectangle canvas;string error=screenDraft.Validate(PartyDisplays.Read(),SelectedPlayers,out areas,out canvas);if(error!="")throw new InvalidOperationException(error);
            PartyScreenConfig.Save(ScreenConfigPath,screenDraft);screenStatus.Text="校准草稿已保存，尚未应用到游戏；目前游戏仍使用原有分屏布局。";
        }catch(Exception ex){screenStatus.Text="未保存："+ex.Message;}
    }
    void CloseScreenOverlays(){if(screenOverlayTimer!=null){screenOverlayTimer.Stop();screenOverlayTimer.Dispose();screenOverlayTimer=null;}foreach(var f in screenOverlays)f.Dispose();screenOverlays.Clear();}
    void SelectScreenCalibration(){setupTabs.SelectedIndex=1;}
    void ShowScreenPreview(bool players){
        CloseScreenOverlays();Rectangle[] areas;Rectangle union;
        if(players){var error=screenDraft.Validate(PartyDisplays.Read(),SelectedPlayers,out areas,out union);if(error!="")throw new InvalidOperationException(error);}
        else areas=PartyDisplays.Read().Select(d=>d.Bounds).ToArray();
        IntPtr previous=PartyDisplays.SetThreadDpiAwarenessContext(new IntPtr(-4));
        try{for(int i=0;i<areas.Length;i++){var f=new PartyScreenOverlay(areas[i],(players?"玩家 ":"屏幕 ")+(i+1)+"\n5 秒后自动关闭",PartyScreenDiagram.Colors[i%4]);screenOverlays.Add(f);f.Show();}}
        finally{if(previous!=IntPtr.Zero)PartyDisplays.SetThreadDpiAwarenessContext(previous);}
        screenOverlayTimer=new Timer{Interval=5000};screenOverlayTimer.Tick+=(s,e)=>CloseScreenOverlays();screenOverlayTimer.Start();
    }
}

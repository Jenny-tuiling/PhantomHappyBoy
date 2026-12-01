using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Reflection;
class ScreenCalibrationTests {
    static int passed;
    static void Check(bool value,string name){if(!value)throw new Exception(name);passed++;}
    static PartyDisplay D(string name,int x,int y,int w,int h){return new PartyDisplay{Device=name,X=x,Y=y,Width=w,Height=h};}
    static string Validate(PartyScreenConfig c,PartyDisplay[] d,int n){Rectangle[] a;Rectangle r;return c.Validate(d,n,out a,out r);}
    [STAThread] public static void Main(){
        var d=new[]{D("A",-1920,0,1920,1080),D("B",0,0,2560,1440),D("C",2560,0,1080,1920),D("D",0,1440,1920,1080)};
        var c=PartyScreenConfig.Default(d);Rectangle[] a;Rectangle r;
        Check(c.Validate(d,4,out a,out r)=="","mixed landscape portrait and negative origin");
        Check(r==new Rectangle(-1920,0,5560,2520),"canvas includes gaps and offset rows");
        Check(a[2]==d[2].Bounds,"portrait screen aspect unchanged");
        c.Players[0].Device="D";c.Players[3].Device="A";
        Check(c.Validate(d,4,out a,out r)=="" && a[0]==d[3].Bounds,"seat order independent of screen order");
        var legacy=new JavaScriptSerializer().Serialize(c).Replace("\"Device\":\"D\"}","\"Device\":\"D\",\"Left\":20,\"Top\":30,\"Right\":40,\"Bottom\":50}");
        c=new JavaScriptSerializer().Deserialize<PartyScreenConfig>(legacy);
        Check(c.Validate(d,4,out a,out r)=="" && a[0]==d[3].Bounds,"old margins ignored and original assignment retained");
        Check(c.Protocol(d,4).StartsWith("PBZSCREENS1 4\n0 1440 1920 1080 0 1440 1920 1080\n"),"automatic full-screen plan follows player order");
        c.Players[1].Device="D";Check(Validate(c,d,4)!="","duplicate screen rejected");
        c=PartyScreenConfig.Default(d);c.Players[3].Device="missing";
        Check(Validate(c,d,3)=="" && Validate(c,d,4)!="","inactive missing seat does not block three players");
        Check(Validate(c,d.Take(3).ToArray(),3)!="","disconnected topology requires revalidation");
        var tiny=new[]{D("A",0,0,100,100)};Check(Validate(PartyScreenConfig.Default(tiny),tiny,1)!="","unsupported small screen explained");
        c=PartyScreenConfig.Default(d);c.Version=2;Check(Validate(c,d,4)!="","unknown schema rejected");
        var overlap=new[]{D("A",0,0,1920,1080),D("B",100,0,1920,1080)};
        Check(Validate(PartyScreenConfig.Default(overlap),overlap,2)!="","overlap rejected");
        var wide=new[]{D("A",0,0,9000,1080),D("B",9000,0,9000,1080)};
        Check(Validate(PartyScreenConfig.Default(wide),wide,2)!="","GPU canvas bound enforced");
        c=PartyScreenConfig.Default(d);var folder=Path.Combine(Path.GetTempPath(),"pbz-screen-test-"+Guid.NewGuid());Directory.CreateDirectory(folder);
        try{var path=Path.Combine(folder,"screen_calibration.json");PartyScreenConfig.Save(path,c);c.Players[0].Device="B";c.Players[1].Device="A";PartyScreenConfig.Save(path,c);
            var loaded=new JavaScriptSerializer().Deserialize<PartyScreenConfig>(File.ReadAllText(path));
            Check(loaded.Players[0].Device=="B" && Validate(loaded,d,4)=="","atomic JSON round trip");
            Check(Directory.GetFiles(folder).Length==1,"save only screen config no controller files");
        }finally{Directory.Delete(folder,true);}
        Application.EnableVisualStyles();
        using(var form=new FourPlayerSetup(true)){
            var tabs=(TabControl)typeof(FourPlayerSetup).GetField("setupTabs",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
            Check(tabs.TabPages.Count==4 && tabs.TabPages[1].Text=="屏幕校准","independent calibration tab");
            form.ShowInTaskbar=false;form.StartPosition=FormStartPosition.Manual;form.Location=new Point(-32000,-32000);form.Show();
            foreach(var size in new[]{new Size(1100,790),new Size(810,620)}){
                form.ClientSize=size;tabs.SelectedIndex=1;Application.DoEvents();form.PerformLayout();
                Check(tabs.TabPages.Count==4,"tab survives native handle creation");
                foreach(var text in new[]{"识别屏幕","预览玩家边界","刷新屏幕","恢复默认","保存校准草稿"}){
                    var b=FindButton(tabs.TabPages[1],text);Check(b!=null && b.Visible,"visible action "+text);
                    var rButton=tabs.TabPages[1].RectangleToClient(b.RectangleToScreen(b.ClientRectangle));
                    Check(tabs.TabPages[1].ClientRectangle.Contains(rButton),"action fits viewport "+text+" "+size);
                }
            }
        }
        Console.WriteLine("Screen calibration: "+passed+" checks passed");
    }
    static Button FindButton(Control parent,string text){foreach(Control c in parent.Controls){if(c is Button && c.Text==text)return (Button)c;var b=FindButton(c,text);if(b!=null)return b;}return null;}
}

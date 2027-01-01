namespace Manager;

public record Bulletin(long Id,DateTime At,int Destination,string Text,bool Warning,bool Seen,int Count=1);
public partial class Store {
    internal void InitInbox(){
        using var db=Open();using var q=db.CreateCommand();
        q.CommandText="""
            CREATE TABLE IF NOT EXISTS inbox(id INTEGER PRIMARY KEY AUTOINCREMENT, ts INTEGER, dest INTEGER, body TEXT, warning INTEGER, seen INTEGER, hits INTEGER);
            CREATE TABLE IF NOT EXISTS notification_options(id INTEGER PRIMARY KEY, quiet INTEGER);
            DELETE FROM inbox WHERE ts < unixepoch()-604800;
            """;
        q.ExecuteNonQuery();
    }
    internal bool Post(int destination,string text,bool warning,DateTimeOffset at){
        if(destination is <0 or >8||string.IsNullOrWhiteSpace(text))throw new ArgumentException();
        using var db=Open();using var tx=db.BeginTransaction();using var q=db.CreateCommand();
        q.Transaction=tx;
        q.Parameters.AddWithValue("$dest",destination);q.Parameters.AddWithValue("$body",text);
        q.Parameters.AddWithValue("$warning",warning);q.Parameters.AddWithValue("$ts",at.ToUnixTimeSeconds());
        q.CommandText="""
            UPDATE inbox SET hits=hits+1,ts=$ts
            WHERE id=(SELECT id FROM inbox WHERE seen=0 AND dest=$dest AND body=$body AND warning=$warning AND ts>$ts-300 ORDER BY id DESC LIMIT 1);
            """;
        var fresh=q.ExecuteNonQuery()==0;
        if(fresh){
            q.CommandText="""
                INSERT INTO inbox(ts,dest,body,warning,seen,hits) VALUES($ts,$dest,$body,$warning,0,1);
                DELETE FROM inbox WHERE id IN (SELECT id FROM inbox ORDER BY ts DESC,id DESC LIMIT -1 OFFSET 100);
                """;
            q.ExecuteNonQuery();
        }
        tx.Commit();return fresh;
    }
    internal List<Bulletin> Inbox(){
        using var db=Open();using var q=db.CreateCommand();
        q.CommandText="SELECT id,ts,dest,body,warning,seen,hits FROM inbox WHERE ts>=unixepoch()-604800 ORDER BY ts DESC,id DESC LIMIT 100";
        using var r=q.ExecuteReader();var rows=new List<Bulletin>();
        while(r.Read())rows.Add(new(r.GetInt64(0),DateTimeOffset.FromUnixTimeSeconds(r.GetInt64(1)).LocalDateTime,
            r.GetInt32(2),r.GetString(3),r.GetBoolean(4),r.GetBoolean(5),r.GetInt32(6)));
        return rows;
    }
    internal void MarkSeen(long? id=null){
        using var db=Open();using var q=db.CreateCommand();
        q.CommandText="UPDATE inbox SET seen=1 WHERE $id IS NULL OR id=$id";
        q.Parameters.AddWithValue("$id",(object?)id??DBNull.Value);q.ExecuteNonQuery();
    }
    internal void ClearSeen(){
        using var db=Open();using var q=db.CreateCommand();q.CommandText="DELETE FROM inbox WHERE seen=1";q.ExecuteNonQuery();
    }
    internal DateTimeOffset QuietUntil(){
        using var db=Open();using var q=db.CreateCommand();q.CommandText="SELECT quiet FROM notification_options WHERE id=1";
        return DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(q.ExecuteScalar()));
    }
    internal void SetQuiet(DateTimeOffset until){
        using var db=Open();using var q=db.CreateCommand();q.CommandText="INSERT OR REPLACE INTO notification_options VALUES(1,$until)";
        q.Parameters.AddWithValue("$until",until.ToUnixTimeSeconds());q.ExecuteNonQuery();
    }
}
public partial class Shell {
    List<Bulletin> messages=[];
    DateTimeOffset quietUntil;
    int inboxFilter;
    int Unread=>messages.Count(m=>!m.Seen);
    bool Quiet=>quietUntil>DateTimeOffset.UtcNow;
    string QuietLabel()=>Quiet?L("恢复提醒","Resume alerts")+"  ·  "+quietUntil.LocalDateTime.ToString("HH:mm"):L("静音 1 小时","Mute for 1 hour");
    ContentControl? bell;
    void RefreshBell(){
        if(bell==null)return;
        var icons=new Grid();
        icons.Children.Add(Glyph("Alert",()=>Go(8),Dashboard.Pages[8],false));
        if(Unread>0){
            var count=Box(T(Unread>99?"99+":Unread.ToString(),10,"#FFFFFF",650),Red,9);
            count.Padding=new(5,1,5,2);count.HorizontalAlignment=HorizontalAlignment.Right;count.VerticalAlignment=VerticalAlignment.Top;
            count.IsHitTestVisible=false;icons.Children.Add(count.Space(r:-5,t:-5));
        }
        bell.Content=icons;bell.ToolTip=Dashboard.Pages[8]+" · Ctrl+N";
    }
    void ToggleQuiet(){
        if(render)return;
        var next=Quiet?DateTimeOffset.UnixEpoch:DateTimeOffset.UtcNow.AddHours(1);
        store!.SetQuiet(next);quietUntil=next;
        if(page==8)Draw();
        Say(Quiet?L("已暂停弹窗，通知仍会保留","Pop-ups muted. Messages are still saved."):L("已恢复提醒","Alerts resumed"));
    }
    void Publish(int destination,string text,bool warning=false,bool popup=false){
        if(render||store==null||quitting)return;
        try{
            bool fresh=store.Post(destination,text,warning,DateTimeOffset.Now);
            messages=store.Inbox();RefreshBell();
            if(page==8)Draw();
            if(fresh&&popup&&vm.C.Alerts&&!Quiet)
                tray?.ShowBalloonTip(3500,"Codex Manager · "+Dashboard.Pages[destination],text,
                    warning?System.Windows.Forms.ToolTipIcon.Warning:System.Windows.Forms.ToolTipIcon.Info);
        }catch(Exception e){Log.Warning("Notification {Type}",e.GetType().Name);}
    }
    void MarkMessages(long? id=null){
        if(render)return;
        store!.MarkSeen(id);messages=store.Inbox();RefreshBell();
    }
    void NotificationCenter(){
        var segment=Seg([L("全部","All"),L("未读","Unread"),L("异常","Warnings")],inboxFilter,i=>{inboxFilter=i;Draw();},small?72:86);
        segment.HorizontalAlignment=HorizontalAlignment.Left;
        var quiet=Btn(QuietLabel(),null,ToggleQuiet);
        var clear=Btn(L("清除已读","Clear read"),null,()=>Confirm(L("清除已读通知","Clear read messages"),
            L("未读通知和运行日志将保留。","Unread messages and the activity log will be kept."),L("清除","Clear"),()=>{
                HideForm();if(render)return;store!.ClearSeen();messages=store.Inbox();Draw();
            }),plain:true);
        clear.IsEnabled=messages.Any(m=>m.Seen);
        Put(Pair(segment,H(quiet.Space(r:12),clear)),14);
        var filtered=messages.Where(m=>inboxFilter==0||(inboxFilter==1?!m.Seen:m.Warning)).ToList();
        var box=V(Pair(T(L($"未读 {Unread} 条",$"{Unread} unread"),16,Ink,600),
            T(L("最近 7 天 · 最多 100 条","Last 7 days · Up to 100"),12.5,Soft)).Space(b:12));
        if(filtered.Count==0){
            var empty=V(Square("CheckmarkCircle",Green,46),T(inboxFilter==2?L("没有异常通知","No warnings"):L("暂无待查看的通知","You're all caught up"),16,Ink,600).Space(t:12));
            empty.HorizontalAlignment=HorizontalAlignment.Center;box.Children.Add(empty.Space(t:48,b:48));
        }
        foreach(var msg in filtered){
            var dest=msg.Destination==8?6:msg.Destination;
            var label=T(msg.Text,14,msg.Seen?Soft:Ink,msg.Seen?400:550,true);
            var details=V(label,T(Dashboard.Pages[dest]+"   ·   "+msg.At.ToString("MM-dd HH:mm:ss")+(msg.Count>1?"   × "+msg.Count:""),12.5,Soft).Space(t:5));
            var row=new DockPanel();
            row.Children.Add(Led(msg.Seen?Line:Blue,7).Space(r:12));
            row.Children.Add(Square(symbols[dest],msg.Warning?Orange:Blue,37).Space(r:13));
            var controls=H();
            if(!msg.Seen)controls.Children.Add(Btn(L("标为已读","Mark read"),null,()=>{MarkMessages(msg.Id);Draw();},plain:true).Space(r:10));
            controls.Children.Add(Glyph("ChevronRight",()=>{MarkMessages(msg.Id);if(dest==7)settingsTab=0;Go(dest);},L("查看","Open")+" · "+Dashboard.Pages[dest]));
            row.Children.Add(Pair(details.Space(r:10),controls));
            box.Children.Add(Rule());box.Children.Add(row.Space(t:16,b:16));
        }
        Put(Card(box,20));
        var preference=V(T(L("桌面提醒","Desktop alerts"),14.5,Ink,550),
            T(L("静音只暂停桌面弹窗。未读状态和通知记录保存在本机。","Muting only pauses pop-ups. Messages and read status stay on this PC."),12.5,Soft,400,true).Space(t:4));
        Put(Card(Pair(preference.Space(r:10),Toggle(vm.C.Alerts,()=>{vm.C.Alerts=!vm.C.Alerts;Save(L("通知偏好已更新","Alerts updated"));},L("桌面提醒","Desktop alerts"))),17));
    }
}

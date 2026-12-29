using System.Text.Json;
using System.Text.Json.Nodes;
using System.Globalization;

static class BehaviorChecks {
    public static int Run() {
        var config=JsonSerializer.Deserialize<Options>("""{"Chime":false,"Periods":false,"Polish":true}""");
        if(config.Chime||!config.Polish||!config.Fast||!config.BuiltIn||config.Volume!=100||
            config.WarmIdle||config.SaveStats||config.SendWords||config.Periods||config.Silence!=500)return 70;
        if(new Options(Theme:(GlassTheme)99,Volume:400,OffsetY:-42).Normalize()!=new Options(OffsetY:0))return 71;
        if(!config.Refraction||JsonSerializer.Deserialize<Options>("""{"Refraction":false}""").Normalize().Refraction)return 102;
        if(!CheckRefraction())return 103;
        var s=new StreamText(new Options(Words:"科德克斯=Codex\n问句=问题\n问句子=长句"));
        string Fix(string t)=>s.Format(t,true);
        if(Fix("我在用科德克斯，打开 chat gpt 和 blender。")!="我在用 Codex，打开 ChatGPT 和 Blender")return 72;
        if(Fix("问句子？问句！")!="长句？问题！"||Fix("codex.example.com mycodex cOdEx.exe")!="codex.example.com mycodex cOdEx.exe")return 73;
        if(Fix("路径 a.b，v1.2.3，1.75 元。")!="路径 a.b，v1.2.3，1.75 元")return 74;
        if(Fix("行一\n行二\t\u2028下一行。").Any(char.IsControl))return 75;
        try{new Lexicon(new(Words:"a=B\na=C"));return 76;}catch(FormatException){}
        var spec=new StreamText(new Options(Units:true,Commas:false,Questions:false,Exclamations:false,Symbols:true));
        if(spec.Format("体重 15 千克，耗时 20 毫秒！",true)!="体重 15kg耗时 20ms")return 77;
        if(spec.Format("输入句号。",true)!="。"||spec.Format("输入逗号",false)!=""||
            spec.Format("输入空格",true)!=" "||spec.Format("发送",true)!="发送")return 78;
        if(spec.Format("1,234.56",true)!="1,234.56")return 79;
        var stable=new StreamText(new Options(Stable:true));
        string Event(int i,string t,bool end=false)=>stable.Update(new JsonObject{["sentence_id"]=i,["text"]=t,["sentence_end"]=end});
        if(Event(1,"好")!="好"||Event(1,"好😀")!="好😀"||Event(1,"好😀",true)!="好😀")return 80;
        if(Event(1,"旧",true)!="好😀"||Event(2,"测试",true)!="好😀测试")return 81;
        if(stable.Update(new JsonObject{["heartbeat"]=true})!=null)return 82;
        if(StreamText.Diff("你👨‍👩‍👦好","你好吗")!=(2,"好吗")||StreamText.Diff("e\u0301","e")!=(1,"e"))return 83;
        var meter=new Meter();
        for(int i=0;i<10;i++)meter.Observe(new byte[Audio.FrameBytes],20+i*20);
        if(meter.Speech!=0||meter.Level!=0||meter.Bytes/32!=200)return 84;
        var signal=Enumerable.Repeat((byte)32,Audio.FrameBytes).ToArray();
        for(int i=0;i<3;i++)meter.Observe(signal,220+i*20);
        if(meter.Speech!=200||meter.Level<=.5)return 85;
        foreach(bool begin in new[]{true,false})foreach(bool soft in new[]{true,false}) {
            var normal=Cue.Wave(begin,soft,100);var muted=Cue.Wave(begin,soft,0);
            var lower=Cue.Wave(begin,soft,40);
            int header=normal.AsSpan().IndexOf("data"u8)+8;
            if(header<12||muted[header..].Any(x=>x!=0)||normal.Length!=muted.Length||lower.Length!=normal.Length)return 86;
            for(int j=header;j<normal.Length-1;j+=2)
                if(BitConverter.ToInt16(normal,j)*40/100!=BitConverter.ToInt16(lower,j))return 87;
        }
        // The numeric IDs are shared by saved options and the settings picker.
        GlassTheme[] stored=[GlassTheme.Liquid,GlassTheme.Frost,GlassTheme.Night,GlassTheme.Hidden,
            GlassTheme.Record,GlassTheme.Level,GlassTheme.Track,GlassTheme.Slim];
        for(int id=0;id<stored.Length;id++){
            var json=JsonSerializer.Serialize(new Options(Theme:stored[id]));
            if((int)stored[id]!=id||JsonSerializer.Deserialize<Options>(json).Normalize().Theme!=stored[id])return 96;
        }
        foreach(float dpi in new[]{.8f,1f,1.25f,1.5f,2f,2.5f,3f}) {
            var area=new Rectangle(-1440,-800,1440,800);
            var styles=new HashSet<int>();
            foreach(var theme in Enum.GetValues<GlassTheme>()){
                using var img=Indicator.Base(dpi,theme);
                byte alpha=img.GetPixel(img.Width/2,img.Height/2).A;
                if((alpha==0)!=(theme==GlassTheme.Hidden))return 88;
                if(theme==GlassTheme.Liquid&&alpha is <15 or >160)return 101;
                if(theme!=GlassTheme.Hidden){
                    int speaking=RenderSample(img,dpi,theme,Phase.Listening,1);
                    if(!styles.Add(speaking))return 97;
                    if((int)theme>=4){
                        if(speaking==RenderSample(img,dpi,theme,Phase.Listening,0))return 98;
                        foreach(var phase in Enum.GetValues<Phase>()){
                            if(phase==Phase.Listening)continue;
                            int active=RenderSample(img,dpi,theme,phase,1);
                            if(speaking==active)return 99;
                            if(phase==Phase.Offline&&active==RenderSample(img,dpi,theme,phase,0))return 98;
                        }
                        using var label=Indicator.Base(dpi,theme,dpi<1.5f?"正在收尾":"Finishing");
                        if(label.Width<=img.Width||label.Height!=img.Height)return 100;
                        using var g=Graphics.FromImage(label);
                        Indicator.Content(g,dpi,0,.24,Phase.Finishing,theme);
                    }
                }
                foreach(var place in Enum.GetValues<Placement>())
                foreach(var origin in new[]{new Point(-1440,-800),new Point(-70,-40),new Point(-750,-382)}) {
                    var box=new Rectangle(origin,new(620,188));
                    var opt=new Options(Place:place,Theme:theme,OffsetX:100,OffsetY:0);
                    var pt=Indicator.Position(area,box,dpi,img.Size,opt,new Rectangle(origin,new Size(1,24)));
                    if(!area.Contains(new Rectangle(pt,img.Size)))return 89;
                }
            }
        }
        var target=new EditorTarget([1,2],new Rectangle(36,19,850,42),Composing:true);
        using var session=new Session(new());
        if(session.WaitForIme(target))return 90;
        session.lastTyped=Environment.TickCount64;
        if(!session.WaitForIme(target))return 91;
        session.lastTyped-=1550;
        if(session.WaitForIme(target))return 92;
        if(!TestEditSequences())return 93;
        if(!EditorTarget.CanEditLegacy(42,0x100000)||EditorTarget.CanEditLegacy(42,0x100040)||
           EditorTarget.CanEditLegacy(42,0x20100000)||EditorTarget.CanEditLegacy(42,0x100001)||
           EditorTarget.CanEditLegacy(42,0x500000)||EditorTarget.CanEditLegacy(1,0x100000))return 94;
        if(!Connection.MayPrime(false,0,false,false)||Connection.MayPrime(true,0,false,false)||
            Connection.MayPrime(false,1,false,false)||Connection.MayPrime(false,0,true,false)||
            Connection.MayPrime(false,0,false,true)||Connection.DelayMs(0)!=50000||Connection.DelayMs(3)!=300000)return 95;
        return 0;
    }
    static bool CheckRefraction(){
        // A synthetic ramp reveals both direction and strength without reading the desktop.
        const int w=Indicator.W,h=Indicator.H;
        using var lens=new Indicator.LocalLens(1);
        var samples=Enumerable.Range(0,w*h).Select(k=>(k%w)*4*0x010101).ToArray();
        var pixels=new int[samples.Length];
        int Grey(int x)=>pixels[h/2*w+x]&255;
        if(lens.Refract(samples,pixels)||pixels[0]!=0||Math.Abs(Grey(w/2)-108)>1||
            Grey(1)<=16||Grey(w-2)>=192)return false;
        int centre=Grey(w/2);
        lens.Refract(samples,pixels,5,0);
        if(Grey(w/2)!=centre+20)return false;
        Array.Fill(samples,0xffffff);
        return lens.Refract(samples,pixels);
    }
    // Compare images from the same run, so antialiasing and fonts need no golden files.
    static int RenderSample(Bitmap plate,float dpi,GlassTheme theme,Phase phase,float volume){
        using var frame=(Bitmap)plate.Clone();
        using(var g=Graphics.FromImage(frame))Indicator.Content(g,dpi,volume,.24,phase,theme);
        var signature=new HashCode();
        int stride=Math.Max(1,(int)Math.Ceiling(dpi));
        for(int y=frame.Height/4;y<frame.Height*3/4;y+=stride)
            for(int x=frame.Width/4;x<frame.Width*3/4;x+=stride)
                signature.Add(frame.GetPixel(x,y).ToArgb());
        return signature.ToHashCode();
    }
    static bool TestEditSequences(){
        var rng=new Random(641);
        string[] glyphs=["你","好"," ", "来","去","😀","工","程","，","e\u0301","🌍","v","7"];
        var b=new EditBoundary();string previous="";
        int available=0;
        for(int i=0;i<10000;i++){
            if(rng.Next(4)==0){b.Freeze();available=0;}
            string next=string.Concat(Enumerable.Range(0,rng.Next(0,32)).Select(_=>glyphs[rng.Next(glyphs.Length)]));
            var (erase,add)=b.Plan(previous,next);
            if(erase>available||erase<0)return false;
            available+=StringInfo.ParseCombiningCharacters(add).Length-erase;
            b.Applied(erase,add);
            if(b.Editable!=available)return false;
            previous=next;
        }
        return true;
    }
}

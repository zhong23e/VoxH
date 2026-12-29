using System.Globalization;

// Tracks the only part of the editor we own: the uninterrupted voice suffix after the last manual edit.
sealed class EditBoundary {
    public int Editable {get;private set;}
    public long ResumeAt {get;private set;}
    // Re-sample the editor after the host has processed paste, cut or undo.
    public long RequireFreshAfter {get;private set;}
    public void ExternalEdit(long now){
        Editable=0;
        RequireFreshAfter=now+200;
        ResumeAt=Math.Max(ResumeAt,RequireFreshAfter);
    }
    public void Freeze(int pauseMs=0) {
        Editable=0;
        ResumeAt=Math.Max(ResumeAt,Environment.TickCount64+pauseMs);
    }
    public (int erase,string add) Plan(string before,string after) {
        var diff=StreamText.Diff(before,after);
        if(diff.erase<=Editable)return diff;
        int protectedCount=diff.erase-Editable;
        var newStarts=StringInfo.ParseCombiningCharacters(diff.add);
        if(newStarts.Length==0)return (Editable,"");
        var oldStarts=StringInfo.ParseCombiningCharacters(before);
        int start=oldStarts.Length-diff.erase;
        // Align the protected prefix to a prefix of the new text. A length-only boundary can
        // duplicate or drop words when the recognizer inserts or removes a filler on the left.
        int keep=Math.Min(protectedCount,newStarts.Length);
        if(protectedCount<=96) {
            int end=Math.Min(newStarts.Length,protectedCount+48);
            Span<int> row=stackalloc int[end+1];
            for(int j=0;j<=end;j++)row[j]=j;
            int best=int.MaxValue;
            for(int i=1;i<=protectedCount;i++){
                int diagonal=row[0];row[0]=i;
                var a=Grapheme(before,oldStarts,start+i-1);
                for(int j=1;j<=end;j++){
                    bool match=a.SequenceEqual(Grapheme(diff.add,newStarts,j-1));
                    int value=Math.Min(diagonal+(match?0:1),1+Math.Min(row[j],row[j-1]));
                    diagonal=row[j];row[j]=value;
                    if(i==protectedCount) {
                        int score=value*8+(match?0:15)+Math.Min(3,Math.Abs(j-i));
                        if(score<best){best=score;keep=j;}
                    }
                }
            }
        }
        return (Editable,keep>=newStarts.Length?"":diff.add[newStarts[keep]..]);
    }
    static ReadOnlySpan<char> Grapheme(string s,int[] starts,int i)=>
        s.AsSpan(starts[i],(i+1<starts.Length?starts[i+1]:s.Length)-starts[i]);
    public void Applied(int erased,string added) {
        Editable=Math.Max(0,Editable-erased)+StringInfo.ParseCombiningCharacters(added).Length;
    }
    public static bool Check() {
        var b=new EditBoundary();string field="原文",last="";
        void Voice(string text) {
            var (n,add)=b.Plan(last,text);
            if(n>b.Editable)throw new Exception();
            var starts=StringInfo.ParseCombiningCharacters(field);
            if(n>0)field=field[..starts[^n]];
            field+=add;b.Applied(n,add);last=text;
        }
        Voice("今添");Voice("今天");b.Freeze(500);field+="【我打的】";
        Voice("今天来测式");Voice("今天来测试");
        if(field!="原文今天【我打的】来测试")return false;
        b.Freeze();field+="X";Voice("明天来测试");Voice("明天来测试一下");
        if(field!="原文今天【我打的】来测试X一下")return false;
        b.Freeze();Voice("明天来测试");
        return b.Editable==0&&field.EndsWith("X一下")&&
            b.Plan("今天去","今天我们去吃饭")== (0,"吃饭")&&
            b.Plan("今天我们去","今天去吃饭")== (0,"吃饭")&&
            b.Plan("我😀","我😀新")== (0,"新");
    }
}

// An interim result can echo the tail that the user just erased. Advance the
// recognizer's virtual prefix without emitting keystrokes. A fresh syllable or
// an unrelated suffix immediately ends suppression.
sealed class DeletionFence {
    string erased="",context="";
    long until,voice;
    // How much of the deleted suffix is still in the recognizer's virtual text.
    int visible;
    public void Clear(){erased=context="";until=0;visible=0;}
    // A typed replacement ends the run of backspaces, but its keystrokes
    // do not establish that we have heard any new speech.
    public void Typed()=>context="";
    bool Expired(long speech,long now)=>now>=until||speech>voice+90;
    public void Mark(string owned,long speech,long now){
        if(owned.Length!=0){Clear();context=owned;}
        else if(Expired(speech,now)){Clear();return;}
        else if(context.Length==0)return;
        int[] indices=StringInfo.ParseCombiningCharacters(context);
        erased=context[indices[^1]..]+erased;
        visible=erased.Length;
        context=context[..indices[^1]];voice=speech;until=now+3500;
    }
    public string Advance(string before,string after,long speech,long now){
        if(erased.Length==0)return before;
        if(Expired(speech,now)){Clear();return before;}
        // A final can retract some or all of the deleted word before a
        // later packet restores it. Only track an exact suffix retraction.
        int removed=before.Length-after.Length;
        if(removed>0&&removed<=visible&&before.StartsWith(after,StringComparison.Ordinal)&&
           before.AsSpan().EndsWith(erased.AsSpan(0,visible),StringComparison.Ordinal)){
            visible-=removed;context="";return before;
        }
        if(!after.StartsWith(before,StringComparison.Ordinal)){Clear();return before;}
        if(after.Length==before.Length)return before;
        var tail=after.AsSpan(before.Length);
        int start=visible==erased.Length?0:visible;
        var remaining=erased.AsSpan(start);
        if(tail.StartsWith(remaining,StringComparison.Ordinal)){
            var result=after[..(before.Length+remaining.Length)];Clear();return result;
        }
        if(remaining.StartsWith(tail,StringComparison.Ordinal)){
            visible=start+tail.Length;context="";return after;
        }
        Clear();return before;
    }
}

using NativeUI;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Text;
using static UiaIds;
// Query native UIA on MTA workers. Request no control value, accessible name, document or selected text during normal focus checks.
sealed partial record EditorTarget(int[] Id,Rectangle Bounds,bool Selected=false,Rectangle Caret=default,bool Composing=false,int Offset=-1,bool Search=false,bool Fallback=false) {
    public int Anchor {get;init;}
    public bool WaitForIme(long lastTyped)=>Composing&&lastTyped>0&&Environment.TickCount64-lastTyped<1250;
    public bool SameAs(EditorTarget other)=>other!=null&&Id.AsSpan().SequenceEqual(other.Id);
    public bool Outside(Point p)=>!Bounds.IsEmpty&&!Bounds.Contains(p);
    static readonly Lazy<IUIAutomation> automation=new(()=>{
        IUIAutomation u=new CUIAutomation8();
        if(u is IUIAutomation2 u2){u2.ConnectionTimeout=600;u2.TransactionTimeout=420;}
        return u;
    },LazyThreadSafetyMode.PublicationOnly);
    static IUIAutomation Client=>automation.Value;
    static readonly Lazy<IUIAutomationCacheRequest> metadata=new(()=>{
        var cache=Client.CreateCacheRequest();
        cache.TreeScope=TreeScope.TreeScope_Element;
        cache.TreeFilter=Client.RawViewCondition;
        int[] properties={
            UIA_ControlTypePropertyId,UIA_AutomationIdPropertyId,UIA_IsPasswordPropertyId,UIA_IsEnabledPropertyId,UIA_BoundingRectanglePropertyId,
            UIA_IsValuePatternAvailablePropertyId,UIA_ValueIsReadOnlyPropertyId,UIA_IsTextPatternAvailablePropertyId,
            UIA_IsTextEditPatternAvailablePropertyId,UIA_AriaRolePropertyId,UIA_IsKeyboardFocusablePropertyId,
            UIA_IsTextPattern2AvailablePropertyId,UIA_HasKeyboardFocusPropertyId,UIA_RuntimeIdPropertyId,
            UIA_IsLegacyIAccessiblePatternAvailablePropertyId,UIA_LegacyIAccessibleRolePropertyId,UIA_LegacyIAccessibleStatePropertyId
        };
        foreach(int id in properties)cache.AddProperty(id);
        return cache;
    },LazyThreadSafetyMode.PublicationOnly);
    // Initialize UIA on an MTA thread before the first shortcut. No background
    // inspection of windows or keyboard focus is required for this.
    public static void Prime()=>_ = Task.Run(()=>{try{_ = Cache;}catch{}});
    static IUIAutomationCacheRequest Cache=>metadata.Value;
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetClassNameW(nint h,StringBuilder value,int capacity);
    [DllImport("user32")]static extern int GetWindowLongW(nint h,int index);
    [DllImport("user32")]static extern bool IsWindowEnabled(nint h);
    [DllImport("user32")]static extern bool GetWindowRect(nint h,out tagRECT r);
    [DllImport("user32")]static extern nint SendMessageTimeoutW(nint h,uint msg,nint w,nint l,uint flags,uint ms,out nuint result);
    internal static bool CanEditLegacy(int role,int state)=>role==0x2a&&(state&0x100000)!=0&&(state&0x20400041)==0;
    static int LegacyInt(IUIAutomationElement el,int key) {
        var data=el.GetCachedPropertyValueEx(key,1);
        return data is int i?i:data is uint u?unchecked((int)u):0;
    }
    // Windows EDIT and RichEdit support querying numeric selection offsets. Do not use WM_GETTEXT.
    static EditorTarget NativeEdit(nint h)=>NativeEdit(h,out _);
    static EditorTarget NativeEdit(nint h,out bool allowUia) {
        allowUia=false;
        if(h==0||!IsWindowEnabled(h)||(GetWindowLongW(h,-16)&0x820)!=0||!GetWindowRect(h,out var rect))return null;
        if(SendMessageTimeoutW(h,0xd2,0,0,2,70,out var masking)==0||masking!=0)return null;
        allowUia=true;
        if(SendMessageTimeoutW(h,0xb0,0,0,2,70,out var pos)==0||(uint)pos==uint.MaxValue)return null;
        int start=(int)(pos&65535),end=(int)((pos>>16)&65535);
        return new(new[]{-19,(int)h},Rect(rect),start!=end,Offset:start);
    }
    static string WindowClass(nint h) {
        var name=new StringBuilder(160);
        return h!=0&&GetClassNameW(h,name,160)>0?name.ToString():"";
    }
    // Console hosts run whatever a line ending submits, whichever process owns them.
    public static bool IsConsoleWindow(nint h){
        string cls=WindowClass(h);
        return cls.Equals("ConsoleWindowClass",StringComparison.OrdinalIgnoreCase)||
            cls.Equals("CASCADIA_HOSTING_WINDOW_CLASS",StringComparison.OrdinalIgnoreCase);
    }
    static bool ListOnly(nint h)=>WindowClass(h).Contains("COMBOBOX",StringComparison.OrdinalIgnoreCase)&&(GetWindowLongW(h,-16)&3)==3;
    static bool IsClassic(string cls)=>cls.Equals("Edit",StringComparison.OrdinalIgnoreCase)||
        cls.StartsWith("RichEdit",StringComparison.OrdinalIgnoreCase)||cls.StartsWith("WindowsForms10.EDIT.",StringComparison.OrdinalIgnoreCase)||
        cls.StartsWith("WindowsForms10.RichEdit",StringComparison.OrdinalIgnoreCase);
    static bool IsShellClass(string cls)=>cls.Equals("Progman",StringComparison.OrdinalIgnoreCase)||
        cls.Equals("WorkerW",StringComparison.OrdinalIgnoreCase)||cls.Equals("Shell_TrayWnd",StringComparison.OrdinalIgnoreCase)||
        cls.Equals("Shell_SecondaryTrayWnd",StringComparison.OrdinalIgnoreCase)||cls.Equals("NotifyIconOverflowWindow",StringComparison.OrdinalIgnoreCase)||
        cls.Equals("DV2ControlHost",StringComparison.OrdinalIgnoreCase)||cls.Equals("TaskListThumbnailWnd",StringComparison.OrdinalIgnoreCase)||
        cls.Equals("#32768",StringComparison.OrdinalIgnoreCase);
    static bool SharedEditorHost(string cls)=>
        cls.StartsWith("FLUTTER_",StringComparison.OrdinalIgnoreCase)||
        cls.Equals("FLUTTERVIEW",StringComparison.OrdinalIgnoreCase)||
        cls.Equals("WeChatMainWndForPC",StringComparison.OrdinalIgnoreCase)||
        cls.Equals("ChatWnd",StringComparison.OrdinalIgnoreCase)||
        cls.StartsWith("Qt5",StringComparison.OrdinalIgnoreCase)||
        cls.StartsWith("Qt6",StringComparison.OrdinalIgnoreCase);
    static bool IsSelfDrawnClass(string cls)=>
        SharedEditorHost(cls)||
        cls.Equals("CASCADIA_HOSTING_WINDOW_CLASS",StringComparison.OrdinalIgnoreCase)||
        cls.Equals("ConsoleWindowClass",StringComparison.OrdinalIgnoreCase)||
        cls.Equals("GHOST_WindowClass",StringComparison.OrdinalIgnoreCase)||
        cls.Equals("SunAwtFrame",StringComparison.OrdinalIgnoreCase)||
        cls.Equals("TscShellContainerClass",StringComparison.OrdinalIgnoreCase)||
        cls.Equals("OPContainerClass",StringComparison.OrdinalIgnoreCase)||
        cls.Equals("SDL_app",StringComparison.OrdinalIgnoreCase)||
        cls.StartsWith("GLFW",StringComparison.OrdinalIgnoreCase);
    public static bool IsFastFallback(nint window,nint focus)=>
        IsSelfDrawnClass(WindowClass(focus))||IsSelfDrawnClass(WindowClass(window));
    static bool NativeBlocked(nint window,nint focus) {
        if(window==0||!IsWindowEnabled(window)||IsShellClass(WindowClass(window)))return true;
        if(focus!=0) {
            string cls=WindowClass(focus);
            if(!IsWindowEnabled(focus)||IsShellClass(cls)||ListOnly(focus))return true;
            if(IsClassic(cls)) {
                if((GetWindowLongW(focus,-16)&0x820)!=0)return true;
                if(SendMessageTimeoutW(focus,0xd2,0,0,2,70,out var masking)==0||masking!=0)return true;
            }
        }
        return false;
    }
    // CachedIsPassword alone defaults to false when a provider omits the property.
    // A window, a cursor or a writable Value pattern cannot identify a text field.
    internal static bool IdentifiedField(int kind,string role,object password,bool legacy)=>
        password is false&&(kind is UIA_EditControlTypeId or UIA_DocumentControlTypeId or UIA_ComboBoxControlTypeId||
            role is "textbox" or "searchbox" or "combobox"||legacy);
    static bool VerifiedField(IUIAutomationElement el,bool allowWebGroup=false){
        if(el==null||el.CachedIsEnabled==0)return false;
        bool legacy=Available(el,UIA_IsLegacyIAccessiblePatternAvailablePropertyId);
        int state=legacy?LegacyInt(el,UIA_LegacyIAccessibleStatePropertyId):0;
        if((state&0x20400041)!=0||el.GetCachedPropertyValueEx(UIA_IsPasswordPropertyId,1) is not false)return false;
        string role=el.CachedAriaRole?.Trim().ToLowerInvariant();
        if(IdentifiedField(el.CachedControlType,role,false,
            legacy&&CanEditLegacy(LegacyInt(el,UIA_LegacyIAccessibleRolePropertyId),state)))return true;
        // Chromium exposes bare contenteditable and plaintext-only as a Group.
        // FromCached additionally requires a writable text selection. Never
        // extend the compatibility or microphone hint paths to generic groups.
        return allowWebGroup&&el.CachedControlType==UIA_GroupControlTypeId&&role=="group"&&
            el.CachedIsKeyboardFocusable!=0&&Available(el,UIA_IsTextEditPatternAvailablePropertyId)&&
            Available(el,UIA_IsTextPatternAvailablePropertyId)&&!Available(el,UIA_IsValuePatternAvailablePropertyId)&&
            el.CurrentFrameworkId=="Chrome";
    }
    static bool UnsafeElement(IUIAutomationElement el)=>!VerifiedField(el)||el.CachedHasKeyboardFocus==0||
        el.CachedControlType is 50000 or 50002 or 50005 or 50007 or 50011 or 50013 or 50019 or 50024||
        Available(el,UIA_IsValuePatternAvailablePropertyId)&&el.GetCachedPropertyValueEx(UIA_ValueIsReadOnlyPropertyId,1) is not false||
        Available(el,UIA_IsLegacyIAccessiblePatternAvailablePropertyId)&&(LegacyInt(el,UIA_LegacyIAccessibleStatePropertyId)&0x20400041)!=0;
    [DllImport("user32")]static extern uint GetWindowThreadProcessId(nint hwnd,out uint process);
    internal static bool UniqueFocusedChild(int count,int host,int provider,bool focused)=>
        count==1&&host>0&&provider==host&&focused;
    // Some Qt and Flutter providers initially return a container, even when a
    // child reports keyboard focus. Query only that container and never pick
    // the first Edit found under it. A stale tree can have two focused children.
    static IUIAutomationElement SharedEditor(IUIAutomationElement el,nint focus){
        if(el==null||focus==0||GetWindowThreadProcessId(focus,out var owner)==0||
           el.CurrentProcessId!=(int)owner||el.CachedIsEnabled==0||el.CachedIsPassword!=0||
           (LegacyInt(el,UIA_LegacyIAccessibleStatePropertyId)&0x20000000)!=0)return null;
        if(el.CachedControlType is UIA_PaneControlTypeId or UIA_GroupControlTypeId or
           UIA_CustomControlTypeId or UIA_DocumentControlTypeId){
            var condition=Client.CreatePropertyCondition(UIA_HasKeyboardFocusPropertyId,true);
            var matches=el.FindAllBuildCache(TreeScope.TreeScope_Descendants,condition,Cache);
            if(matches==null||matches.Length>1)return null;
            if(matches.Length==1){
                var child=matches.GetElement(0);
                if(child==null||!UniqueFocusedChild(matches.Length,(int)owner,child.CurrentProcessId,
                    child.CachedHasKeyboardFocus!=0))return null;
                el=child;
            }
        }
        return UnsafeElement(el)?null:el;
    }
    public static bool IsHardBlocked(nint window,nint focus) {
        try{
            if(NativeBlocked(window,focus))return true;
            var el=Client.GetFocusedElementBuildCache(Cache);
            return SharedEditorHost(WindowClass(focus))?SharedEditor(el,focus)==null:UnsafeElement(el);
        }
        catch{return true;}
    }
    // KuGou exposes a focused Edit with a writable Value pattern, but no HWND or
    // runtime ID of its own. Never treat the entire player as a text editor.
    public bool KuGouSearch=>Fallback&&Id is [-24, ..];
    internal static EditorTarget SearchIdentity(nint focus,int owner,int provider,Rectangle box,
            bool focused,bool enabled,bool password,bool writable) {
        if(focus==0||owner<=0||provider!=owner||!focused||!enabled||password||!writable||
           box.Width<=0||box.Height<=0)return null;
        return new([-24,owner,unchecked((int)focus),box.X,box.Y,box.Width,box.Height],box,Search:true,Fallback:true);
    }
    public static bool IsKuGouWindow(nint focus)=>WindowClass(focus).Equals("kugou_ui",StringComparison.OrdinalIgnoreCase);
    public static EditorTarget ReadKuGou(nint focus,int owner){
        if(!IsKuGouWindow(focus)||!IsWindowEnabled(focus))return null;
        var el=Client.GetFocusedElementBuildCache(Cache);
        if(UnsafeElement(el)||el.CachedControlType!=UIA_EditControlTypeId)return null;
        return SearchIdentity(focus,owner,el.CurrentProcessId,Rect(el.CachedBoundingRectangle),
            el.CachedHasKeyboardFocus!=0,el.CachedIsEnabled!=0,el.CachedIsPassword!=0,
            Available(el,UIA_IsValuePatternAvailablePropertyId)&&
            el.GetCachedPropertyValueEx(UIA_ValueIsReadOnlyPropertyId,1) is false);
    }
    public bool Composer=>Fallback&&Id is [-25, ..];
    // Use the same snapshot for permission and identity. A window class alone is
    // never evidence of writability. A missing runtime ID still requires bounds.
    internal static EditorTarget FallbackIdentity(nint window,nint focus,int provider,int[] id,Rectangle box,
        bool composer,bool safe,bool writable){
        if(!safe||!writable||window==0||focus==0||provider<=0||box.Width<=0||box.Height<=0)return null;
        return new([composer?-25:-23,(int)window,(int)focus,provider,box.X,box.Y,box.Width,box.Height,..id??[]],box,Fallback:true);
    }
    public static EditorTarget TryFallback(nint window,nint focus,bool composer=false,bool caret=false) {
        try{
            if(NativeBlocked(window,focus))return null;
            var el=Client.GetFocusedElementBuildCache(Cache);
            if(SharedEditorHost(WindowClass(focus)))el=SharedEditor(el,focus);
            if(UnsafeElement(el))return null;
            bool edit=el.CachedControlType==UIA_EditControlTypeId||el.CachedAriaRole is "textbox" or "searchbox";
            bool writable=Available(el,UIA_IsValuePatternAvailablePropertyId)&&(!composer||caret||edit)||
                CanEditLegacy(LegacyInt(el,UIA_LegacyIAccessibleRolePropertyId),LegacyInt(el,UIA_LegacyIAccessibleStatePropertyId))||
                (edit||composer&&caret)&&Available(el,UIA_IsTextEditPatternAvailablePropertyId);
            if(Available(el,UIA_IsTextPatternAvailablePropertyId)){
                var range=(el.GetCurrentPattern(UIA_TextPatternId) as IUIAutomationTextPattern)?.GetSelection();
                if(range?.Length!=1||NonEmpty(range.GetElement(0)))return null;
                var readOnly=range.GetElement(0).GetAttributeValue(UIA_IsReadOnlyAttributeId);
                if(readOnly is true)return null;
                writable|=readOnly is false&&(edit||composer&&caret);
            }
            return FallbackIdentity(window,focus,el.CurrentProcessId,el.GetCachedPropertyValue(UIA_RuntimeIdPropertyId) as int[],
                Rect(el.CachedBoundingRectangle),composer,true,writable);
        }catch{return null;}
    }
    static Rectangle Rect(tagRECT rect)=>rect.right>rect.left&&rect.bottom>rect.top?
        Rectangle.FromLTRB(rect.left,rect.top,rect.right,rect.bottom):Rectangle.Empty;
    [DllImport("user32")]static extern nint GetAncestor(nint h,uint flags);
    [DllImport("user32")]static extern nint WindowFromPoint(Point p);
    [DllImport("user32")]static extern bool GetCursorPos(out Point p);
    // Hit testing is a second way of locating a focused editor, not permission
    // to type at the mouse pointer. A parent must own keyboard focus itself.
    static EditorTarget FocusedAtPointer(nint focus,bool caret){
        if(focus==0||!GetCursorPos(out var pt))return null;
        nint root=GetAncestor(focus,2),hit=WindowFromPoint(pt);
        if(root==0||hit==0||GetAncestor(hit,2)!=root)return null;
        var el=Client.ElementFromPointBuildCache(new tagPOINT{x=pt.X,y=pt.Y},Cache);
        var walker=Client.RawViewWalker;
        for(int depth=0;depth<5&&el!=null;depth++){
            if(el.GetCachedPropertyValueEx(UIA_IsPasswordPropertyId,1) is not false||el.CachedIsEnabled==0)return null;
            if(el.CachedHasKeyboardFocus!=0){
                var t=FromCached(el,caret);
                if(t!=null&&!t.Bounds.IsEmpty&&t.Bounds.Contains(pt))return t;
                return null;
            }
            if(el.CachedControlType is UIA_DocumentControlTypeId or UIA_EditControlTypeId or UIA_ComboBoxControlTypeId)break;
            el=walker.GetParentElementBuildCache(el,Cache);
        }
        return null;
    }
    // An AutomationId is only unique among siblings. Require the original
    // provider, parent, role and position too. Keep only a per-process hash.
    static EditorTarget WithAnchor(IUIAutomationElement el,EditorTarget target,EditorTarget previous){
        if(target==null)return null;
        if(previous is {Anchor:not 0}&&target.SameAs(previous))return target with{Anchor=previous.Anchor};
        try{
            var key=el.CachedAutomationId;
            if(string.IsNullOrWhiteSpace(key)||el.CachedHasKeyboardFocus==0)return target;
            var parent=Client.RawViewWalker.GetParentElement(el)?.GetRuntimeId();
            if(parent==null||parent.Length<2)return target;
            var hash=new HashCode();
            hash.Add(key);hash.Add(el.CachedControlType);
            foreach(int item in parent)hash.Add(item);
            return target with {Anchor=hash.ToHashCode()};
        }catch{return target;}
    }
    internal bool SameSlot(EditorTarget other)=>other!=null&&Anchor!=0&&Anchor==other.Anchor&&
        !other.Selected&&!other.Composing&&!Bounds.IsEmpty&&Bounds==other.Bounds;
    public static EditorTarget Read(bool caret=false,nint focus=0,int attempt=0,EditorTarget previous=null,Action<int[]> writableHint=null) {
        // The native edit style bit guards password and read-only controls independently of UIA.
        string cls=WindowClass(focus);
        bool classic=IsClassic(cls);
        bool shared=SharedEditorHost(cls);
        if(focus!=0&&(!IsWindowEnabled(focus)||(classic&&(GetWindowLongW(focus,-16)&0x820)!=0)||
           (cls.Contains("COMBOBOX",StringComparison.OrdinalIgnoreCase)&&(GetWindowLongW(focus,-16)&3)==3)))return null;
        if(classic){
            var native=NativeEdit(focus,out bool allowUia);
            if(native!=null||!allowUia)return native;
        }
        try {
            // Some providers create their accessibility tree only upon first
            // contact. Re-fetch directly on retries instead of reusing a wrapper.
            var el=attempt>1&&attempt%2==0?Client.GetFocusedElement()?.BuildUpdatedCache(Cache):Client.GetFocusedElementBuildCache(Cache);
            if(shared)el=SharedEditor(el,focus);
            if(el!=null) {
                if(el.CachedIsPassword!=0||el.CachedIsEnabled==0)return null;
                // A narrow fast path: focused, enabled, non-password, writable text.
                // Selection, composition and caret may still need cross-process calls.
                if(writableHint!=null&&el.CachedHasKeyboardFocus!=0&&VerifiedField(el)&&
                   (el.CachedControlType==UIA_EditControlTypeId||el.CachedAriaRole is "textbox" or "searchbox")&&
                   Available(el,UIA_IsValuePatternAvailablePropertyId)&&
                   el.GetCachedPropertyValueEx(UIA_ValueIsReadOnlyPropertyId,1) is false&&
                   el.GetCachedPropertyValue(UIA_RuntimeIdPropertyId) is int[] {Length:>0} id)
                    writableHint(id);
                var target=el.CachedHasKeyboardFocus!=0?FromCached(el,caret):null;
                if(target!=null)return previous==null?target:WithAnchor(el,target,previous);
                if(shared)return null;
                if(classic) {
                    var fallback=Client.ElementFromHandleBuildCache(focus,Cache);
                    return FromCached(fallback,caret);
                }
                if(el.CachedControlType is UIA_EditControlTypeId or UIA_ComboBoxControlTypeId)return null;
                if(attempt>=2&&FocusedAtPointer(focus,caret) is {} hit)return hit;
                // Some browsers focus a document before its child editor becomes active.
                // Descend only to a focused child, never to an arbitrary editor in the page.
                if(attempt!=1&&el.CachedControlType is (UIA_DocumentControlTypeId or UIA_PaneControlTypeId or UIA_GroupControlTypeId)) {
                    var focused=Client.CreatePropertyCondition(UIA_HasKeyboardFocusPropertyId,true);
                    for(int depth=0;depth<3;depth++) {
                        el=el.FindFirstBuildCache(TreeScope.TreeScope_Descendants,focused,Cache);
                        if(el==null||el.CachedIsPassword!=0||el.CachedIsEnabled==0)return null;
                        if(FromCached(el,caret) is {} child)return child;
                    }
                }
                return null;
            }
        }catch(COMException){}catch(InvalidCastException){}catch(InvalidOperationException){}
        if(!shared&&attempt>=2)try{return FocusedAtPointer(focus,caret);}catch{}
        return null;
    }
    static bool Available(IUIAutomationElement el,int id)=>el.GetCachedPropertyValue(id) is true;
    static bool NonEmpty(IUIAutomationTextRange range)=>range!=null&&
        range.CompareEndpoints(TextPatternRangeEndpoint.TextPatternRangeEndpoint_Start,range,TextPatternRangeEndpoint.TextPatternRangeEndpoint_End)!=0;
    static Rectangle RangeBounds(IUIAutomationTextRange range){
        var r=range?.GetBoundingRectangles();
        if(r==null||r.Length<4||r[3]<=0)return Rectangle.Empty;
        return new((int)r[0],(int)r[1],Math.Max(1,(int)r[2]),(int)Math.Ceiling(r[3]));
    }
    internal static bool CanProbeTextChild(bool focused,bool text,bool rich,bool editableLegacy)=>
        focused&&(text||rich||editableLegacy);
    static EditorTarget FromCached(IUIAutomationElement el,bool caret=false) {
        if(!VerifiedField(el,allowWebGroup:true))return null;
        var kind=el.CachedControlType;
        var role=(el.CachedAriaRole??"").Trim().ToLowerInvariant();
        bool edit=kind==UIA_EditControlTypeId,doc=kind==UIA_DocumentControlTypeId;
        bool combo=kind==UIA_ComboBoxControlTypeId||role=="combobox";
        bool textbox=role is "textbox" or "searchbox";
        bool custom=kind is UIA_CustomControlTypeId or UIA_GroupControlTypeId or UIA_PaneControlTypeId or UIA_TextControlTypeId;
        if(!edit&&!doc&&!combo&&!textbox&&!custom)return null;
        bool value=Available(el,UIA_IsValuePatternAvailablePropertyId);
        bool text=Available(el,UIA_IsTextPatternAvailablePropertyId);
        bool rich=Available(el,UIA_IsTextEditPatternAvailablePropertyId);
        if(combo&&(!value||(!text&&!rich)))return null;
        // Some providers report keyboard focus on a text child while only
        // the parent is marked focusable. Still require writable evidence below.
        bool legacy=custom&&el.CachedHasKeyboardFocus!=0&&Available(el,UIA_IsLegacyIAccessiblePatternAvailablePropertyId)&&
            CanEditLegacy(LegacyInt(el,UIA_LegacyIAccessibleRolePropertyId),LegacyInt(el,UIA_LegacyIAccessibleStatePropertyId));
        if(custom&&!textbox&&!combo&&el.CachedIsKeyboardFocusable==0){
            if(!CanProbeTextChild(el.CachedHasKeyboardFocus!=0,text,rich,legacy)||UnsafeElement(el))return null;
        }
        if(value) {
            object readOnly=el.GetCachedPropertyValueEx(UIA_ValueIsReadOnlyPropertyId,1);
            if(readOnly is true)return null;
            if(readOnly is not false) {
                var vp=el.GetCurrentPattern(UIA_ValuePatternId) as IUIAutomationValuePattern;
                if(vp==null||vp.CurrentIsReadOnly!=0)return null;
            }
        }
        bool writable=edit||textbox||(value&&(combo||doc||text||rich));
        bool selected=false,composing=false;
        Rectangle cursor=Rectangle.Empty;
        if(text) {
            try {
                if(el.GetCurrentPattern(UIA_TextPatternId) is IUIAutomationTextPattern tp) {
                    var sel=tp.GetSelection();
                    if(sel!=null&&sel.Length>0) {
                        var range=sel.GetElement(0);
                        var readOnly=range.GetAttributeValue(UIA_IsReadOnlyAttributeId);
                        if(readOnly is true)return null;
                        if(!writable)writable=readOnly is false;
                        selected=sel.Length>1||NonEmpty(range);
                        if(caret&&!selected)cursor=RangeBounds(range);
                    }
                }
            }catch(COMException){if(!writable)return null;}
        }
        writable|=legacy;
        if(!writable)return null;
        if(rich) {
            try {
                if(el.GetCurrentPattern(UIA_TextEditPatternId) is IUIAutomationTextEditPattern te)
                    composing=NonEmpty(te.GetActiveComposition());
            }catch(COMException){}
        }
        if(caret&&!selected&&cursor.IsEmpty&&Available(el,UIA_IsTextPattern2AvailablePropertyId)) {
            try {
                if(el.GetCurrentPattern(UIA_TextPattern2Id) is IUIAutomationTextPattern2 tp2) {
                    var range=tp2.GetCaretRange(out int active);
                    if(active!=0)cursor=RangeBounds(range);
                }
            }catch(COMException){}
        }
        var id=el.GetCachedPropertyValue(UIA_RuntimeIdPropertyId) as int[]??el.GetRuntimeId();
        if(id==null||id.Length==0)return null;
        return new(id,Rect(el.CachedBoundingRectangle),selected,cursor,composing,Search:role=="searchbox");
    }
    // Only for an explicit undo gesture or opt-in learning after editing a voice
    // suffix. A bounded range ending at the same collapsed caret, never a document.
    internal string Tail(nint focus,int count) {
        if(Fallback||Id[0]==-23||count is <1 or >160)return null;
        try{
            var el=Client.GetFocusedElementBuildCache(Cache);
            if(el==null||el.CachedHasKeyboardFocus==0||el.CachedIsPassword!=0||el.CachedIsEnabled==0)return null;
            var target=FromCached(el);
            if(target==null||target.Selected||target.Composing)return null;
            if(Id[0]==-19){
                if(!SameAs(NativeEdit(focus))||el.CurrentNativeWindowHandle!=focus)return null;
            }else if(!SameAs(target))return null;
            return ReadSuffix(el,count);
        }catch{return null;}
    }
    static string ReadSuffix(IUIAutomationElement el,int count){
        try{
            if(el.GetCurrentPattern(UIA_TextPatternId) is not IUIAutomationTextPattern tp)return null;
            var ranges=tp.GetSelection();
            if(ranges==null||ranges.Length!=1)return null;
            var range=ranges.GetElement(0);
            if(range==null||NonEmpty(range))return null;
            range.MoveEndpointByUnit(TextPatternRangeEndpoint.TextPatternRangeEndpoint_Start,TextUnit.TextUnit_Character,-count);
            return range.GetText(count);
        }catch{return null;}
    }
    sealed class ProbeForm:Form {
        protected override bool ShowWithoutActivation=>true;
    }
    public static int ControlsTest() {
        using var form=new ProbeForm{ShowInTaskbar=false,Opacity=0,FormBorderStyle=FormBorderStyle.None};
        var input=new TextBox{Text="plain"};var alt=new TextBox();var ro=new TextBox{ReadOnly=true};
        var pass=new TextBox{UseSystemPasswordChar=true};var masked=new TextBox{PasswordChar='*'};var send=new Button{Text="Send"};
        var rich=new RichTextBox{Text="test"};var disabled=new TextBox{Enabled=false};
        var selection=new TextBox{Text="only test fixtures"};
        var dropdown=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
        Control[] items={input,alt,ro,pass,send,rich,disabled,selection,dropdown,masked};
        for(int i=0;i<items.Length;i++){items[i].Top=28*i;form.Controls.Add(items[i]);}
        var ids=items.Select(c=>c.Handle).ToArray();
        selection.Select(1,3);
        int count=0;
        var check=Task.Run(()=>{
            var results=ids.Select(id=>{
                
                var target=ListOnly(id)?null:FromCached(Client.ElementFromHandleBuildCache(id,Cache),true);Interlocked.Increment(ref count);return target;
            }).ToArray();
            int fail=0;
            for(int i=0;i<results.Length;i++)if((results[i]!=null)!=(i is 0 or 1 or 5 or 7))fail|=1<<i;
            if(results[0]!=null&&results[0].SameAs(results[1]))fail|=2048;
            if(results[7]?.Selected!=true)fail|=512;
            if(NativeEdit(ids[0])==null||NativeEdit(ids[2])!=null||NativeEdit(ids[3])!=null||
                NativeEdit(ids[6])!=null||NativeEdit(ids[7]) is not {Selected:true,Offset:1})fail|=4096;
            foreach(int index in new[]{0,1,2,3,5,6,7,8,9}){
                var active=Read(false,ids[index],2);
                if((active!=null)!=(index is 0 or 1 or 5 or 7))fail|=8192;
            }
            return fail;
        });
        var watch=Stopwatch.StartNew();
        while(!check.IsCompleted&&watch.ElapsedMilliseconds<5000){Application.DoEvents();Thread.Sleep(2);}
        return check.IsCompletedSuccessfully?check.Result:1024+count;
    }
    // Optional read-only compatibility check. No activation, typing or access to document content.
    public static int AntigravityTest() {
        return Task.Run(()=>{
            try {
                var proc=Process.GetProcessesByName("Antigravity").FirstOrDefault(p=>p.MainWindowHandle!=0);
                if(proc==null)return 30;
                var root=Client.ElementFromHandle(proc.MainWindowHandle);
                var wanted=Client.CreatePropertyCondition(UIA_ControlTypePropertyId,UIA_ComboBoxControlTypeId);
                
                var boxes=root.FindAllBuildCache(TreeScope.TreeScope_Descendants,wanted,Cache);
                if(boxes.Length==0)return 31;
                for(int i=0;i<boxes.Length;i++) {
                    var box=boxes.GetElement(i);
                    if(box.CachedIsEnabled==0||box.CachedIsPassword!=0)continue;
                    var target=FromCached(box,true);
                    if(target==null||target.Bounds.IsEmpty)return 32;
                    if(box.CachedHasKeyboardFocus!=0&&target.Selected)return 36;
                    if(target.WaitForIme(0))return 37;
                    var again=FromCached(box.BuildUpdatedCache(Cache));
                    if(!target.SameAs(again))return 33;
                    return 0;
                }
                return 34;
            }catch{return 35;}
        }).GetAwaiter().GetResult();
    }
    public static bool Test() {
        var a=new EditorTarget(new[]{1,3,2},new Rectangle(10,10,150,40));
        return a.SameAs(new(new[]{1,3,2},Rectangle.Empty))&&!a.SameAs(null)&&
            !a.SameAs(new(new[]{1,3,4},a.Bounds))&&a.Outside(new Point(180,30))&&!a.Outside(new Point(45,20));
    }
}


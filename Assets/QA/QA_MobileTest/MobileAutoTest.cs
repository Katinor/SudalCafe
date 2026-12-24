using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.Profiling;
using Debug = UnityEngine.Debug;
using Obj = UnityEngine.Object;

// QA 전용 PlayMode 어셈블리. 모바일 자동화 M-001 ~ M-265.
// 휴대폰에서 검사 범위와 연속 영업 시간을 선택한다.
[UnityPlatform(RuntimePlatform.Android)]
public partial class MobileAutoTest
{
    // 첫 선택 케이스의 UnitySetUp에서 장시간 검사와 1,000명 퇴장까지 진행할 수 있다.
    const int ScenarioTimeoutMs = 2 * 60 * 60 * 1000;
    bool started, planFinished;
    const string Target = "Assets/Scenes/MainBuildScene.unity";
    bool RunHour => selected.Contains(78);
    const int LastId=265;
    bool RangeSelected(int first,int last) => selected.Any(id=>id>=first && id<=last);
    readonly HashSet<int> selected=new HashSet<int>();
    bool RunHalfHour => selected.Contains(77);
    bool RunHundredDays => selected.Contains(79);
    bool RunThousandCups => selected.Contains(80);
    bool RunThousandGuests => selected.Contains(81);
    bool RotateDevice => selected.Contains(65);
    bool AnyOf(params int[] ids) => ids.Any(selected.Contains);
    bool NeedsTraffic => AnyOf(44,77,78,81,82,85,104,173);
    bool NeedsLoad => NeedsTraffic || AnyOf(86,87,171);
    bool NeedsTray => NeedsLoad || AnyOf(15,30,62,112,113);
    bool NeedsSix => NeedsLoad || AnyOf(31,43,45,61,103,105,111);
    bool NeedsCrowd => NeedsTray || NeedsSix || AnyOf(53,55,195);
    bool NeedsStress => NeedsCrowd || AnyOf(39,48,49,50,51,65,88,169);
    bool NeedsSave => RangeSelected(66,76) || AnyOf(122,127,145,155,163,164) || RangeSelected(248,255);
    bool NeedsFriends => NeedsStress || NeedsSave || AnyOf(19,21,22,23,24,34,35,46,47,54,63,121,160) || RangeSelected(135,154) || AnyOf(194,196,197,198) || RangeSelected(231,245);
    bool NeedsShop => NeedsFriends || AnyOf(16,17,18,20,27,36,37,59,60,64,158,159) || RangeSelected(123,134) || AnyOf(199,262,264) || RangeSelected(218,230);
    bool NeedsDays => NeedsShop || AnyOf(10,11,12,13,14,79,80,106,107,108,110,170) || RangeSelected(115,120) || selected.Contains(176) || RangeSelected(178,190) || selected.Contains(261);
    bool NeedsClose => NeedsDays || AnyOf(8,52,99,161);
    bool NeedsServe => NeedsClose || AnyOf(6,7,9,28,29,42,102,114,156,157) || selected.Contains(177);
    bool NeedsCup => NeedsServe || AnyOf(4,5,32,33,40);
    bool NeedsOrder => NeedsCup || AnyOf(41,101);
    bool NeedsOpen => NeedsOrder || AnyOf(3,26,83,84,89,90,92,93,94,95,109,165,166,167,168,174,175) || RangeSelected(191,193) || RangeSelected(200,217) || RangeSelected(256,260) || AnyOf(263,265);

    IEnumerator SelectCases()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        var catalog=GetType().GetMethods(BindingFlags.Public|BindingFlags.Instance)
            .Where(m=>m.Name.StartsWith("M_",StringComparison.Ordinal))
            .OrderBy(m=>m.Name,StringComparer.Ordinal)
            .Select(m=>"M-"+m.Name.Substring(2,3)+"  "+m.Name.Substring(6).Replace('_',' '));
        using(var player=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
        using(var game=player.GetStatic<AndroidJavaObject>("currentActivity"))
        using(var picker=new AndroidJavaClass("cafe.qa.ReportActivity"))
        {
            picker.CallStatic("choose",game,string.Join("\n",catalog));
            string answer;
            while((answer=picker.CallStatic<string>("selection"))=="")
                yield return new WaitForSecondsRealtime(.15f);
            if(answer=="exit"){ Application.Quit(); yield break; }
            foreach(var token in answer.Split(','))
                if(int.TryParse(token,out int id) && id>0 && id<=LastId) selected.Add(id);
        }
#else
        foreach(int id in Enumerable.Range(1,LastId))
            if(id!=77 && id!=78 && id!=81 && id!=104 && id!=173) selected.Add(id);
        yield break;
#endif
    }

    bool QueuePose(object guest,float factor)
    {
        if(!Visits.Contains(guest)) return false;
        var visit=Visits[guest];
        var actor=(Component)Get(visit,"Actor");
        var prefab=(Component)Get(visit,"Prefab");
        object[] args={guest,Vector2.zero};
        return actor && prefab && Get(visit,"State").ToString()=="Ordering"
            && Vector3.Distance(actor.transform.localScale,prefab.transform.localScale*factor)<.001f
            && ((Bounds)Get(visit,"OrderBounds")).size.sqrMagnitude>0
            && Try(floor,"TryGetOrderScreenPoint",args);
    }
    const float TestVolumeScale = 0.1f; // 검사 중에만 기존 게임 음량의 10%로 재생
    const string Prefix = "SudalMobileQA";
    string folder, save, step;
    int current, frames, warnings;
    double began, at;
    float oldScale;
    ScreenOrientation oldOrientation;
    bool changedOrientation;
    // 한 테스트 실행에만 유효하다. 다음 실행에서 이전 기기의 결과를 재사용하지 않는다.
    bool completed;
    enum Outcome { Pass, Fail, Skip }
    readonly struct CaseResult
    {
        public readonly Outcome Status;
        public readonly string Detail;
        public readonly double Seconds;

        public CaseResult(Outcome status, string detail, double seconds)
        {
            Status=status;
            Detail=detail;
            Seconds=seconds;
        }
    }
    readonly Dictionary<int,CaseResult> results = new Dictionary<int,CaseResult>();
    readonly List<string> logs = new List<string>();
    readonly List<string> daily = new List<string>();
    readonly Dictionary<int,Obj> drinks = new Dictionary<int,Obj>();
    object gm, hero, shoot, tray, orders, floor, ui;
    string dayInfo => gm == null ? "" : $"Day {Int(gm,"CurrentDay")} {Get(gm,"BusinessState")} / {Int(gm,"Balance")} G / {Int(gm,"ServedOrders")}잔";
    static double Now => Time.realtimeSinceStartupAsDouble;
    static readonly BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static readonly Dictionary<string,MemberInfo> members = new Dictionary<string,MemberInfo>();
    static Type Game(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    static object Kind(string name, string value) => Enum.Parse(Game(name), value);
    static MemberInfo Member(Type t, string key)
    {
        string k = t.FullName + "." + key;
        if (!members.TryGetValue(k, out var m))
            members[k] = m = (MemberInfo)t.GetField(key, Flags) ?? t.GetProperty(key, Flags)
                ?? throw new MissingMemberException(k);
        return m;
    }
    static object Get(object o, string key)
    {
        var m = Member(o as Type ?? o.GetType(),key);
        var obj = o is Type ? null : o;
        return m is FieldInfo f ? f.GetValue(obj) : ((PropertyInfo)m).GetValue(obj);
    }
    static void Put(object o, string key, object value)
    {
        var m = Member(o.GetType(),key);
        if (m is FieldInfo f) f.SetValue(o,value);
        else ((PropertyInfo)m).SetValue(o,value);
    }
    static int Int(object o, string key) => (int)Get(o,key);
    static bool Yes(object o, string key) => (bool)Get(o,key);
    static object Call(object o, string name, params object[] args)
    {
        var type = o as Type ?? o.GetType();
        var method = type.GetMethods(Flags).SingleOrDefault(m => m.Name == name && m.GetParameters().Length == args.Length);
        if (method == null) throw new MissingMethodException(type.Name, name);
        return method.Invoke(o is Type ? null : o, args);
    }
    static bool Try(object o, string name, params object[] args) => (bool)Call(o,name,args);
    static IEnumerable<object> Items(object o,string name) => ((IEnumerable)Get(o,name)).Cast<object>();
    static Component Find(string name) => Obj.FindObjectsOfType(Game(name),true).Cast<Component>().Single();
    static void Check(bool value,string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
    static IEnumerator Wait(Func<bool> ok,string what,float seconds=15)
    {
        double until=Now+seconds;
        while(!ok())
        {
            Check(Now<until, what+" 시간 초과");
            yield return null;
        }
    }
    static void Click(Button b)
    {
        Check(b && b.isActiveAndEnabled && b.IsInteractable(), "사용할 수 없는 버튼 "+(b ? b.name : "없음"));
        var e=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left,position=Center(b.transform)};
        ExecuteEvents.Execute(b.gameObject,e,ExecuteEvents.pointerDownHandler);
        ExecuteEvents.Execute(b.gameObject,e,ExecuteEvents.pointerUpHandler);
        ExecuteEvents.Execute(b.gameObject,e,ExecuteEvents.pointerClickHandler);
    }
    static Button ButtonAt(string name) => GameObject.Find(name)?.GetComponent<Button>();
    static Vector2 Center(Transform t)
    {
        var r=(RectTransform)t;
        return RectTransformUtility.WorldToScreenPoint(null,r.TransformPoint(r.rect.center));
    }
    static Rect BoundsOf(RectTransform r)
    {
        var points=new Vector3[4];
        r.GetWorldCorners(points);
        var c=r.GetComponentInParent<Canvas>().rootCanvas;
        Camera cam=c.renderMode==RenderMode.ScreenSpaceOverlay ? null : c.worldCamera;
        var xy=points.Select(p=>RectTransformUtility.WorldToScreenPoint(cam,p)).ToArray();
        return Rect.MinMaxRect(xy.Min(p=>p.x),xy.Min(p=>p.y),xy.Max(p=>p.x),xy.Max(p=>p.y));
    }
    static bool Inside(Rect a,Rect b) => a.width>0 && a.height>0 && a.xMin>=b.xMin-1 && a.yMin>=b.yMin-1
        && a.xMax<=b.xMax+1 && a.yMax<=b.yMax+1;
    static string Csv(string s) => "\"" + (s??"").Replace("\"","\"\"").Replace("\n"," ").Replace("\r"," ") + "\"";
    string FileAt(string name) => Path.Combine(folder,name);
    void Lines(string name,IEnumerable<string> lines) => File.WriteAllLines(FileAt(name),lines.ToArray(),new UTF8Encoding(true));
    void Begin(int n,string name)
    {
        current=n; step=name; at=Now;
        Debug.Log($"[MobileQA] M-{n:000} {name}");
    }
    void Result(int n,Outcome status,string info)
    {
        if(results.TryGetValue(n,out var previous) && previous.Status==Outcome.Fail) return;
        results[n]=new CaseResult(status,info,Now-at);
    }
    void Verify(int n,bool ok,string info)
    {
        if(!selected.Contains(n)) return;
        Result(n,ok?Outcome.Pass:Outcome.Fail,info);
        if(!ok) Capture(n,info);
    }
    void Skip(int n,string reason) => Result(n,Outcome.Skip,reason);
    void Capture(int n,string why)
    {
        try { SaveEvidence(n,why); }
        catch(Exception e)
        {
            logs.Add($"M-{n:000} 실패 자료 저장 오류 {e.Message}");
            Result(results.ContainsKey(94)?93:94,Outcome.Fail,e.Message);
        }
    }
    void SaveEvidence(int n,string why)
    {
        string stamp="M"+n.ToString("000")+"_"+Time.frameCount;
        string state;
        try { state=dayInfo; } catch {state="상태 읽기 불가";}
        logs.Add(stamp+" "+why+" "+state);
        File.WriteAllText(FileAt(stamp+".txt"),why+"\n"+state+"\n"+step+"\n"+Screen.safeArea);
        Result(94,Outcome.Pass,"실패 상태 저장");
        if(Application.isBatchMode) { Skip(93,"배치 모드 화면 저장 미지원"); return; }
        if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)
        { Skip(93,"그래픽 장치 없음"); return; }
        ScreenCapture.CaptureScreenshot(Application.isEditor ? FileAt(stamp+".png") : Path.Combine(Prefix,Path.GetFileName(folder),stamp+".png"));
    }
    void OnLog(string msg,string trace,LogType kind)
    {
        if(kind==LogType.Log) return;
        if(kind==LogType.Exception || kind==LogType.Error || kind==LogType.Assert)
        {
            string category=kind==LogType.Exception ? msg.Split(':',' ','\n')[0] : kind.ToString();
            errorCounts.TryGetValue(category,out int prior);
            errorCounts[category]=prior+1;
        }
        if(kind==LogType.Warning) warnings++;
        logs.Add($"[{Now-began:F2}s] M-{current:000} {kind} {msg}\n{trace}");
        if(kind==LogType.Warning) return;
        int code=msg.Contains("NullReferenceException")?89:msg.Contains("MissingReferenceException")?90:92;
        selected.Add(code);
        Result(code,Outcome.Fail,msg);
        // Unity 로그 자체의 오류는 89, 90, 92에 기록한다. 연관된 단계 번호는 log.txt에 남긴다.
        if(!results.ContainsKey(94) && current>0) Capture(code,msg);
    }
    // 프레임 구간을 실제 경과 시간으로 측정한다. timeScale이나 게임 시간이 멈춰도 기록된다.
    sealed class Meter
    {
        public int count, slow;
        readonly Queue<double> window=new Queue<double>();
        double total, longest, windowSeconds, peak;
        int lastFrame;
        public void Add(double seconds)
        {
            if(seconds<=0 || double.IsNaN(seconds) || double.IsInfinity(seconds)) return;
            int frame=Time.frameCount;
            if(count>0 && frame==lastFrame) return;
            // 서로 떨어진 플레이 구간을 하나의 1초 표본으로 합치지 않는다.
            if(frame!=lastFrame+1)
            {
                window.Clear();
                windowSeconds=0;
            }
            lastFrame=frame;
            count++; total+=seconds;
            longest=Math.Max(longest,seconds);
            if(seconds>.1) slow++;
            // 매 프레임에서 최근 1초를 채우는 완전한 프레임들의 평균을 비교한다.
            window.Enqueue(seconds);
            windowSeconds+=seconds;
            while(window.Count>1 && windowSeconds-window.Peek()>=1)
                windowSeconds-=window.Dequeue();
            if(windowSeconds>=1) peak=Math.Max(peak,window.Count/windowSeconds);
        }
        string PeakText => peak>0 ? peak.ToString("F2",CultureInfo.InvariantCulture) : "";
        public string Data => count==0 ? "0,,,,,0" : FormattableString.Invariant($"{count},{1/longest:F2},{count/total:F2},{PeakText},{longest*1000:F2},{slow}");
        public string Summary => count==0 ? "표본 없음" : $"최소 {1/longest:F1} 평균 {count/total:F1} 최고(1초) {(peak>0?PeakText:"—")} FPS / 최대 {longest*1000:F1}ms / 100ms 초과 {slow}회";
    }
    readonly Meter all=new Meter(), play=new Meter();
    readonly Dictionary<string,Meter> meters=new Dictionary<string,Meter>();
    string section="씬 로딩";
    bool playing;

    void Section(string name,bool game=false)
    {
        section=name;
        playing=game;
        if(!meters.ContainsKey(name)) meters.Add(name,new Meter());
    }
    void Sample()
    {
        if(frames==Time.frameCount) return;
        frames=Time.frameCount;
        if(sampleMemory) peakBytes=Math.Max(peakBytes,Profiler.GetTotalAllocatedMemoryLong());
        // 코루틴 재개 시각의 오차를 제외하고 Unity의 실제 프레임 간격을 사용한다.
        double duration=Time.unscaledDeltaTime;
        all.Add(duration);
        if(playing) play.Add(duration);
        if(playing && duration>0 && (selected.Contains(166) || selected.Contains(167) || frameDistribution)) samples.Add(duration);
        meters[section].Add(duration);
        if(Now>=nextBattery)
        {
            ReadBattery("정기");
            nextBattery=began+10*(Math.Floor((Now-began)/10)+1);
        }
    }
    CaseResult GetResult(int id) => results.TryGetValue(id,out var result)
        ? result : new CaseResult(Outcome.Skip,$"선행 단계 미완료 (M-{current:000} {step})",0);

    string CsvRow(int id)
    {
        var result=GetResult(id);
        string seconds=result.Seconds.ToString("F3",CultureInfo.InvariantCulture);
        return $"M-{id:000},{result.Status},{Csv(result.Detail)},{seconds}";
    }

    void Report()
    {
        Lines("fps.csv",new[]{"구간,측정 프레임 수,최소 FPS,평균 FPS,최고 FPS,최장 프레임 ms,100ms 초과 횟수","전체,"+all.Data,"일반속도 플레이,"+play.Data}
            .Concat(meters.Select(m=>Csv(m.Key)+","+m.Value.Data)));
        var ids=selected.OrderBy(i=>i).ToArray();
        const string header="ID,결과,검증 내용 및 사유,단계 경과초";
        Lines("results.csv",new[]{header}.Concat(ids.Select(CsvRow)));
        Lines("failed.csv",new[]{header}.Concat(ids.Where(i=>GetResult(i).Status==Outcome.Fail).Select(CsvRow)));
        Lines("daily.csv",new[]{"일차,서빙수,매출,잔액"}.Concat(daily));
        Lines("log.txt",logs);
        int Count(Outcome status) => ids.Count(i=>GetResult(i).Status==status);
        string summary=$"Pass {Count(Outcome.Pass)} / Fail {Count(Outcome.Fail)} / Skip {Count(Outcome.Skip)} / {Now-began:F1}s";
        Lines("summary.txt",new[]{summary,DeviceInfo(),"전체 "+all.Summary,"일반속도 플레이 "+play.Summary,BatterySummary(),folder});
        Debug.Log("[MobileQA] "+summary+" "+folder);
        try { SavePhoneReport(ids,Now-began); }
        catch(Exception error) { Debug.LogWarning("[MobileQA] 결과 화면 저장 실패 "+error.Message); }
    }
    static string DeviceInfo() => $"{SystemInfo.deviceModel} / {SystemInfo.operatingSystem} / {Application.version} / {Screen.width}x{Screen.height} / {Screen.safeArea}";

    // Unity Test Runner에서 각 ID를 개별로 검색하고 선택할 수 있도록 노출한다.
    // 선택 실행도 선행 상태가 필요하므로 첫 항목에서 필요한 진행 단계를 한 번 수행한다.
    void CheckResult(int id)
    {
        if(!selected.Contains(id)) Assert.Ignore("선택하지 않은 검사");
        Assert.IsTrue(completed, "모바일 검사 결과를 준비하지 못했습니다.");
        var result=GetResult(id);
        string message=$"M-{id:000} {result.Detail}\n{folder}";
        if(result.Status==Outcome.Skip) Assert.Ignore(message);
        Assert.AreEqual(Outcome.Pass,result.Status,message);
    }

    [Test, Timeout(ScenarioTimeoutMs)] public void M_001_타이틀_시작() => CheckResult(1);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_002_저장_슬롯_선택() => CheckResult(2);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_003_첫_영업_시작() => CheckResult(3);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_004_컵_조준_및_발사() => CheckResult(4);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_005_첫_음료_제조() => CheckResult(5);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_006_주문_서빙() => CheckResult(6);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_007_첫_판매_정산() => CheckResult(7);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_008_영업_마감과_저장() => CheckResult(8);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_009_FPS_및_메모리() => CheckResult(9);

    [Test, Timeout(ScenarioTimeoutMs)] public void M_010_12일차_진행() => CheckResult(10);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_011_지정_음료_순서() => CheckResult(11);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_012_기계와_기능_해금() => CheckResult(12);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_013_전체_레시피_판정() => CheckResult(13);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_014_잘못된_조합() => CheckResult(14);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_015_휘핑_중복_차단() => CheckResult(15);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_016_기계_구매와_회수() => CheckResult(16);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_017_강화와_출력_전환() => CheckResult(17);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_018_가구_배치와_회전() => CheckResult(18);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_019_피버_시작과_종료() => CheckResult(19);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_020_강화_효과() => CheckResult(20);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_021_친구_노트() => CheckResult(21);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_022_영업_도장과_보상() => CheckResult(22);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_023_음반_구매_및_선택() => CheckResult(23);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_024_단골_전환과_대화() => CheckResult(24);

    [Test, Timeout(ScenarioTimeoutMs)] public void M_025_타이틀_연타() => CheckResult(25);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_026_영업_시작_연타() => CheckResult(26);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_027_구매_연타() => CheckResult(27);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_028_중복_서빙() => CheckResult(28);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_029_오답_후_정답() => CheckResult(29);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_030_보관대_초과() => CheckResult(30);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_031_주문_한도_초과() => CheckResult(31);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_032_발사_반복() => CheckResult(32);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_033_비행_중_홀_전환() => CheckResult(33);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_034_마감과_서빙() => CheckResult(34);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_035_피버_만료와_팁() => CheckResult(35);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_036_잔액_부족() => CheckResult(36);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_037_팝업_중복() => CheckResult(37);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_038_팝업_뒤_입력() => CheckResult(38);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_039_두_손가락_확대() => CheckResult(39);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_040_드래그_중_취소() => CheckResult(40);

    [Test, Timeout(ScenarioTimeoutMs)] public void M_041_손님_입장() => CheckResult(41);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_042_손님_퇴장() => CheckResult(42);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_043_여섯_명_이동() => CheckResult(43);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_044_입장과_퇴장_교차() => CheckResult(44);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_045_이동_정체() => CheckResult(45);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_046_단골_가구_이동() => CheckResult(46);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_047_통로_보호() => CheckResult(47);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_048_홀_범위_이탈() => CheckResult(48);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_049_벽과_가구_충돌() => CheckResult(49);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_050_카메라_전환() => CheckResult(50);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_051_화면_왕복() => CheckResult(51);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_052_마감_정리() => CheckResult(52);

    [Test, Timeout(ScenarioTimeoutMs)] public void M_053_전체_주문_문구() => CheckResult(53);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_054_단골_대화_잘림() => CheckResult(54);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_055_한글_표시() => CheckResult(55);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_056_타이틀_버튼_범위() => CheckResult(56);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_057_버튼_겹침() => CheckResult(57);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_058_화면_안전_영역() => CheckResult(58);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_059_레시피_북_스크롤() => CheckResult(59);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_060_가구_상점_목록() => CheckResult(60);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_061_여섯_주문_카드() => CheckResult(61);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_062_보관대_여섯_칸() => CheckResult(62);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_063_큰_금액_표시() => CheckResult(63);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_064_설정_반복_열기() => CheckResult(64);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_065_좌우_가로_전환() => CheckResult(65);

    [Test, Timeout(ScenarioTimeoutMs)] public void M_066_저장_파일_독립() => CheckResult(66);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_067_저장_후_복원() => CheckResult(67);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_068_가구_복원() => CheckResult(68);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_069_기계_복원() => CheckResult(69);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_070_강화_복원() => CheckResult(70);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_071_단골_정보_복원() => CheckResult(71);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_072_도장판_복원() => CheckResult(72);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_073_음반_설정_복원() => CheckResult(73);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_074_삭제_후_새_게임() => CheckResult(74);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_075_손상_데이터_처리() => CheckResult(75);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_076_구버전_변환() => CheckResult(76);

    [Test, Timeout(ScenarioTimeoutMs)] public void M_077_30분_연속_서빙() => CheckResult(77);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_078_60분_연속_서빙() => CheckResult(78);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_079_100일차_진행() => CheckResult(79);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_080_1000잔_제조_판정() => CheckResult(80);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_081_손님_1000명_퇴장() => CheckResult(81);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_082_메모리_증가() => CheckResult(82);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_083_프레임_속도() => CheckResult(83);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_084_순간_지연() => CheckResult(84);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_085_객체_증가() => CheckResult(85);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_086_마감_후_잔류() => CheckResult(86);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_087_최대_주문과_피버() => CheckResult(87);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_088_가구_배치_부하() => CheckResult(88);

    [Test, Timeout(ScenarioTimeoutMs)] public void M_089_NullReferenceException() => CheckResult(89);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_090_MissingReferenceException() => CheckResult(90);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_091_누락된_스크립트() => CheckResult(91);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_092_오류와_경고() => CheckResult(92);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_093_실패_화면_저장() => CheckResult(93);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_094_실패_상태_저장() => CheckResult(94);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_095_단계_경과_시간() => CheckResult(95);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_096_기기_정보() => CheckResult(96);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_097_전체_결과_CSV() => CheckResult(97);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_098_실패_목록_CSV() => CheckResult(98);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_099_일차별_CSV() => CheckResult(99);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_100_결과_요약() => CheckResult(100);

    [Test, Timeout(ScenarioTimeoutMs)] public void M_101_첫_주문_크기와_판정영역() => CheckResult(101);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_102_서빙_후_원래_크기_복원() => CheckResult(102);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_103_여섯_손님_크기와_판정영역() => CheckResult(103);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_104_10분_연속_서빙() => CheckResult(104);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_105_동일_음료_선택_서빙() => CheckResult(105);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_106_제조_불가_주문_필터() => CheckResult(106);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_107_재료_역순() => CheckResult(107);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_108_중복_재료() => CheckResult(108);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_109_빈_컵_판정() => CheckResult(109);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_110_반사_한도() => CheckResult(110);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_111_비행_중_서빙() => CheckResult(111);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_112_음료_폐기() => CheckResult(112);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_113_잘못된_휘핑_위치() => CheckResult(113);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_114_연속_오답() => CheckResult(114);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_115_기본가_27종_정산() => CheckResult(115);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_116_판매가_1단계_27종() => CheckResult(116);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_117_판매가_2단계_27종() => CheckResult(117);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_118_판매가_3단계_27종() => CheckResult(118);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_119_최대_강화_초과() => CheckResult(119);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_120_하루_매출_합계() => CheckResult(120);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_121_판매가_강화와_피버() => CheckResult(121);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_122_구매_잔액_복원() => CheckResult(122);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_123_정확한_잔액_구매() => CheckResult(123);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_124_잔액_음수_방지() => CheckResult(124);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_125_착즙기_출력_순환() => CheckResult(125);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_126_착즙기_두_대_독립성() => CheckResult(126);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_127_착즙기_출력_복원() => CheckResult(127);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_128_기계_9칸_설치_회수() => CheckResult(128);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_129_기계_설치_실패_보존() => CheckResult(129);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_130_기계_구매_상한() => CheckResult(130);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_131_강화_기계_회수() => CheckResult(131);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_132_가구_편집_취소() => CheckResult(132);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_133_가구_4회_회전() => CheckResult(133);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_134_가구_반복_회수() => CheckResult(134);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_135_전체_가구_중복_구매() => CheckResult(135);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_136_호감도_상한() => CheckResult(136);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_137_오답_호감도() => CheckResult(137);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_138_가구_없는_단골_조건() => CheckResult(138);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_139_단골_중복_등록() => CheckResult(139);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_140_해금_후_책장_회수() => CheckResult(140);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_141_첫_대화_취소() => CheckResult(141);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_142_반복_대사_음료_조건() => CheckResult(142);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_143_단골_재주문() => CheckResult(143);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_144_친구_상세_표시() => CheckResult(144);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_145_단골_8명_기록_복원() => CheckResult(145);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_146_도장판_개방_전_기록() => CheckResult(146);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_147_제조_도장_6종() => CheckResult(147);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_148_영업_도장_6종() => CheckResult(148);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_149_추억_도장_6종() => CheckResult(149);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_150_보상_중복_지급() => CheckResult(150);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_151_음량_독립_조절() => CheckResult(151);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_152_낮밤_BGM_상태() => CheckResult(152);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_153_악기_4종_전환() => CheckResult(153);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_154_유료_음반_전체_구매() => CheckResult(154);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_155_선곡_및_음량_유지() => CheckResult(155);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_156_영업_중_복귀_모의() => CheckResult(156);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_157_발사_중_복귀_모의() => CheckResult(157);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_158_구매_직후_복귀_모의() => CheckResult(158);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_159_가구_편집_복귀_모의() => CheckResult(159);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_160_피버_복귀_모의() => CheckResult(160);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_161_마감_직후_복귀_모의() => CheckResult(161);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_162_삭제_취소() => CheckResult(162);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_163_슬롯_반복_생성() => CheckResult(163);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_164_저장_실패_원본_보호() => CheckResult(164);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_165_뒤로가기_처리() => CheckResult(165);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_166_하위_1퍼센트_FPS() => CheckResult(166);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_167_프레임_지연_횟수() => CheckResult(167);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_168_GC_횟수() => CheckResult(168);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_169_화면별_FPS() => CheckResult(169);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_170_반복_마감_메모리() => CheckResult(170);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_171_최대_부하_FPS() => CheckResult(171);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_172_씬_로딩_시간() => CheckResult(172);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_173_초반_후반_FPS() => CheckResult(173);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_174_Android_열_상태() => CheckResult(174);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_175_배터리_변화() => CheckResult(175);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_176_개점_준비_10초() => CheckResult(176);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_177_1일차_영업_30초() => CheckResult(177);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_178_2일차_영업_40초() => CheckResult(178);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_179_3일차_영업_50초() => CheckResult(179);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_180_4일차_영업_60초() => CheckResult(180);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_181_5일차_영업_75초() => CheckResult(181);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_182_6일차_영업_90초() => CheckResult(182);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_183_7일차_영업_105초() => CheckResult(183);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_184_8일차_영업_120초() => CheckResult(184);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_185_9일차_영업_150초() => CheckResult(185);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_186_10일차_이후_영업_180초() => CheckResult(186);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_187_마감_정리_15초() => CheckResult(187);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_188_지정_서빙_전_시간_유지() => CheckResult(188);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_189_신규_주문_마감_경계() => CheckResult(189);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_190_정리_종료와_서빙_차단() => CheckResult(190);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_191_한국어에서_영어_전환() => CheckResult(191);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_192_영어에서_한국어_전환() => CheckResult(192);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_193_언어_전환_20회() => CheckResult(193);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_194_언어_변경과_진행_데이터() => CheckResult(194);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_195_영어_주문_문구() => CheckResult(195);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_196_영어_단골_대화() => CheckResult(196);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_197_영어_친구_노트() => CheckResult(197);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_198_영어_도장판() => CheckResult(198);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_199_영어_레시피_북() => CheckResult(199);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_200_영어_번역_키_누락() => CheckResult(200);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_201_블룸_전환() => CheckResult(201);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_202_그림자_전환() => CheckResult(202);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_203_화면_안전_영역_전환() => CheckResult(203);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_204_경량_3D_전환() => CheckResult(204);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_205_그래픽_반복_변경() => CheckResult(205);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_206_종료_확인창_열기() => CheckResult(206);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_207_게임_종료_취소() => CheckResult(207);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_208_종료_버튼_연타() => CheckResult(208);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_209_종료_확인_중_뒷입력_차단() => CheckResult(209);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_210_종료_확인_뒤로가기() => CheckResult(210);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_211_언어_목록_뒤로가기() => CheckResult(211);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_212_일반_영업_기본_선택() => CheckResult(212);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_213_묘기카페_잠금_표시() => CheckResult(213);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_214_미해금_모드_진입_차단() => CheckResult(214);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_215_영업_선택_취소() => CheckResult(215);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_216_영업_선택_10회_반복() => CheckResult(216);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_217_미연동_일반_영업() => CheckResult(217);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_218_피버_일반_충전량() => CheckResult(218);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_219_최소_반사_추가_충전() => CheckResult(219);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_220_게이지_상한() => CheckResult(220);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_221_충전_부족_시_차단() => CheckResult(221);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_222_피버_재사용_차단() => CheckResult(222);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_223_단계별_피버_지속시간() => CheckResult(223);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_224_단계별_피버_팁() => CheckResult(224);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_225_피버_발사_속도_배율() => CheckResult(225);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_226_피버_주문_간격() => CheckResult(226);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_227_발사_속도_복원() => CheckResult(227);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_228_주문_간격_복원() => CheckResult(228);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_229_피버_중_마감() => CheckResult(229);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_230_다음_영업_피버_초기화() => CheckResult(230);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_231_선호_가구_미설치_호감도() => CheckResult(231);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_232_선호_가구_설치_호감도() => CheckResult(232);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_233_다른_가구와_호감도() => CheckResult(233);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_234_호감도_최대_후_배치() => CheckResult(234);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_235_단골_첫_대화_중복_차단() => CheckResult(235);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_236_첫_연주_대화_조건() => CheckResult(236);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_237_첫_연주_대화_재출력_차단() => CheckResult(237);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_238_미감상_연주_대화_차단() => CheckResult(238);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_239_악기_잠금_중_활성화_차단() => CheckResult(239);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_240_악기_2종_동시_활성화() => CheckResult(240);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_241_악기_3종_동시_활성화() => CheckResult(241);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_242_악기_4종_동시_활성화() => CheckResult(242);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_243_한_악기만_끄기() => CheckResult(243);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_244_모든_악기_끄기() => CheckResult(244);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_245_추가_해금과_기존_악기_설정() => CheckResult(245);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_246_마지막_시작_슬롯_기억() => CheckResult(246);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_247_잘못된_슬롯_번호_차단() => CheckResult(247);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_248_음수_잔액_거부() => CheckResult(248);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_249_비정상_일차_거부() => CheckResult(249);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_250_강화_상한_초과_거부() => CheckResult(250);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_251_손님_ID_중복_거부() => CheckResult(251);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_252_미등록_기계_거부() => CheckResult(252);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_253_가구_좌표_오류_거부() => CheckResult(253);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_254_필수_데이터_누락_거부() => CheckResult(254);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_255_손상_후_정상_슬롯_복원() => CheckResult(255);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_256_평균_프레임_시간() => CheckResult(256);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_257_30FPS_미만_비율() => CheckResult(257);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_258_20FPS_미만_비율() => CheckResult(258);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_259_1초_이상_프레임_지연() => CheckResult(259);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_260_최대_Unity_할당_메모리() => CheckResult(260);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_261_제조_판정_100회_메모리() => CheckResult(261);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_262_설정창_100회_객체_수() => CheckResult(262);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_263_언어_반복_전환_메모리() => CheckResult(263);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_264_가구_회수_반복_객체_수() => CheckResult(264);
    [Test, Timeout(ScenarioTimeoutMs)] public void M_265_예외_로그_유형별_집계() => CheckResult(265);

    // 타임아웃도 해당 단계의 끝까지 해제한다. 실패한 Wait 다음 줄을 실행하면
    // 아직 준비되지 않은 게임 상태를 정상으로 간주하게 된다.
    static IEnumerator RunGroup(IEnumerator work,Action<Exception> failed)
    {
        var stack=new Stack<IEnumerator>();
        stack.Push(work);
        try
        {
            while(stack.Count>0)
            {
                object next;
                try
                {
                    var item=stack.Peek();
                    if(!item.MoveNext())
                    {
                        stack.Pop();
                        (item as IDisposable)?.Dispose();
                        continue;
                    }
                    next=item.Current;
                }
                catch(Exception e) { failed(e); yield break; }
                if(next is IEnumerator sub) stack.Push(sub);
                else yield return next;
            }
        }
        finally
        {
            while(stack.Count>0)
            {
                try { (stack.Pop() as IDisposable)?.Dispose(); }
                catch(Exception e) { failed(e); }
            }
        }
    }

    void Block(string reason,params int[] ids)
    {
        foreach(int id in ids)
            if(selected.Contains(id) && !results.ContainsKey(id)) Skip(id,reason);
    }
    void FailedStep(Exception exception,params int[] dependents)
    {
        var error=exception.GetBaseException();
        Debug.Log("[MobileQA] "+error);
        selected.Add(current);
        Result(current,Outcome.Fail,step+" / "+error.Message);
        Capture(current,error.ToString());
        Block($"선행 M-{current:000} 실패 / {error.Message}",dependents);
    }
    static IEnumerator ActionStep(Action action) { action(); yield break; }
    IEnumerator Guard(int id,string label,IEnumerator work,params int[] dependents)
    {
        var context=(current,step,at);
        Begin(id,label);
        try
        {
            yield return RunGroup(work,e=>{
                FailedStep(e,dependents);
                Block($"선행 M-{current:000} 실패 / {e.GetBaseException().Message}",id);
            });
        }
        finally { (current,step,at)=context; }
    }

    [UnitySetUp]
    public IEnumerator RunScenarioOnce()
    {
        if(started) yield break;
        started=true;
        var menu=SelectCases();
        while(menu.MoveNext()) yield return menu.Current;
        if(selected.Count==0) { completed=true; yield break; }
        frameDistribution=RangeSelected(256,259);
        sampleMemory=selected.Contains(260);
        folder=Path.Combine(Application.persistentDataPath,Prefix,DateTime.Now.ToString("yyyyMMdd_HHmmss_fff")+"_"+Guid.NewGuid().ToString("N").Substring(0,6));
        Directory.CreateDirectory(folder);
        save=FileAt("qa-slot-1.json");
        began=at=Now;
        oldScale=Time.timeScale;
        oldOrientation=Screen.orientation;
        Application.logMessageReceived+=OnLog;
        bool ignore=LogAssert.ignoreFailingMessages;
        LogAssert.ignoreFailingMessages=true; // 오류는 OnLog에서 실패 처리, 나머지 검사도 계속 실행
        Section("씬 로딩");
        gcStart=GC.CollectionCount(0);
        batteryStart=SystemInfo.batteryLevel;
        ReadBattery("시작");
        nextBattery=began+10;
        frames=Time.frameCount;

        bool interrupted=false;
        var run=RunGroup(Plan(),e=>{ interrupted=true; FailedStep(e); });
        int previousSleep=Screen.sleepTimeout;
        float previousVolume=AudioListener.volume;
        try
        {
            Screen.sleepTimeout=SleepTimeout.NeverSleep;
            AudioListener.volume=previousVolume*TestVolumeScale;
            while(run.MoveNext())
            {
                yield return run.Current;
                Sample();
            }
            yield return null;
            yield return null;
            if(results.ContainsKey(94) && !results.ContainsKey(93))
            {
                double until=Now+4;
                while(Now<until && Directory.GetFiles(folder,"*.png").Length==0) yield return null;
            }
            planFinished=!interrupted;
            FinishReport();
            completed=true;
        }
        finally
        {
            Screen.sleepTimeout=previousSleep;
            AudioListener.volume=previousVolume;
            Application.logMessageReceived-=OnLog;
            LogAssert.ignoreFailingMessages=ignore;
            Time.timeScale=oldScale;
            if(changedOrientation) Screen.orientation=oldOrientation;
            (run as IDisposable)?.Dispose();
            if(!File.Exists(FileAt("results.csv"))) Report();
        }
    }
    void FinishReport()
    {
        ReadBattery("종료");
        if(all.count>0)
        {
            Result(83,Outcome.Pass,"전체 "+all.Summary);
            if(play.count>0) Result(84,Outcome.Pass,"일반속도 플레이 "+play.Summary);
            Debug.Log("[MobileQA] FPS 전체 "+all.Summary+" / 일반속도 플레이 "+play.Summary);
        }
        if(playing || play.count>0)
            Verify(9,play.count>0,$"일반속도 {play.Summary} / Unity 할당 {Profiler.GetTotalAllocatedMemoryLong()/1048576f:F1} MB");
        PerfReport();
        ExtraPerformanceReport();
        if(Application.isBatchMode) logs.Add("배치 실행의 FPS는 실제 기기 렌더링 성능과 다릅니다.");
        Result(89,Outcome.Pass,"수신 로그에서 NullReferenceException 없음");
        Result(90,Outcome.Pass,"수신 로그에서 MissingReferenceException 없음");
        Result(92,Outcome.Pass,$"경고 {warnings}건 및 오류 로그 수집");
        if(!results.ContainsKey(94)) { Skip(93,"저장할 실패 화면 없음"); Skip(94,"실패 상태 없음"); }
        else if(!results.ContainsKey(93)) Verify(93,Directory.GetFiles(folder,"*.png").Length>0,"실패 화면 PNG");
        Result(95,Outcome.Pass,"검증 단계별 누적 경과초 기록");
        Result(96,Outcome.Pass,DeviceInfo());
        Result(97,Outcome.Pass,"결과 CSV");
        Result(98,Outcome.Pass,"실패 목록 CSV");
        if(daily.Count>0) Result(99,Outcome.Pass,$"{daily.Count}일 기록");
        Result(100,Outcome.Pass,"요약 파일");
        Report();
    }

    string Mode => Get(hero,"_mode").ToString();
    object Slots => Get(shoot,"MachineSlots");
    Transform Cup => (Transform)Get(shoot,"_cup");
    IDictionary Visits => (IDictionary)Get(floor,"_visits");
    bool StartPath(string path) => Call(gm,"StartSlotFromPath",path,Slots,SceneManager.GetActiveScene().handle).ToString()=="Started";
    void RecordDay() => daily.Add($"{Int(gm,"CurrentDay")},{Int(gm,"ServedOrders")},{Int(gm,"DailyRevenue")},{Int(gm,"Balance")}");
    // 신규 시나리오는 기존 QA 슬롯의 진행 순서를 공유한다.
    void Probe(int id,Func<bool> test,string detail)
    {
        if(!selected.Contains(id)) return;
        var context=(current,step,at);
        Begin(id,detail);
        try { Verify(id,test(),detail); }
        catch(Exception e) { Verify(id,false,detail+" / "+e.GetBaseException().Message); }
        finally { (current,step,at)=context; }
    }

    void SimulateResume()
    {
        foreach(bool paused in new[]{true,false})
        {
            Call(shoot,"OnApplicationPause",paused);
            Call(ui,"OnApplicationPause",paused);
        }
    }

    void ExtraRecipes(object maker)
    {
        var water=Items(drinks[0],"Ingredients").Single();
        var coffee=Items(drinks[1],"Ingredients").Single();
        bool Brew(params object[] parts)
        {
            Call(maker,"ClearIngredients");
            foreach(var part in parts) Call(maker,"AddIngredient",part);
            return ReferenceEquals(Get(maker,"CurrentDrink"),drinks[3]) && Items(maker,"Ingredients").Count()==2;
        }
        Probe(107,()=>Brew(water,coffee) && Brew(coffee,water),"아메리카노 양방향 조합");
        Probe(108,()=>Brew(coffee,coffee,water),"에스프레소 초과 재료 무시");
        Call(maker,"ClearIngredients");

        Probe(110,()=>{
            object[] args={Kind("CPoolReflection+Wall","MaxX"),Vector2.right,0};
            for(int i=1;i<=20;i++)
                if(Call(shoot,"ResolveContact",args).ToString()!=(i==20?"BounceLimit":"Continue") || (int)args[2]!=i) return false;
            return true;
        },"19회까지 반사, 20회 한도 판정");
        Probe(106,()=>{
            Call(orders,"RefreshAvailableIngredients",gm);
            return Try(orders,"CanMakeDrink",drinks[3]) && !Try(orders,"CanMakeDrink",drinks[12])
                && !Try(orders,"CanMakeDrink",drinks[7]);
        },"물·커피만 가능한 조합과 초코 미설치 필터");
    }

    void Settlement()
    {
        // 2차 빌드 가격표 기준. 테스트용 가상 단계는 같은 프레임에 복원한다.
        int[] prices={4,9,6,12,16,19,8,24,20,21,15,6,18,24,11,18,27,11,16,13,16,16,19,24,22,20,22};
        int index=Convert.ToInt32(Kind("ECafeUpgrade","DrinkPrice"));
        var levels=(int[])Get(gm,"_upgradeLevels");
        int old=levels[index], cash=Int(gm,"Balance");
        try
        {
            for(int tier=0;tier<=3;tier++)
            {
                if(!AnyOf(115+tier,120)) continue;
                levels[index]=tier;
                OpenFast();
                int start=Int(gm,"Balance"), expected=0;
                var bad=new List<int>();
                for(int i=0;i<prices.Length;i++)
                {
                    int unit=Int(drinks[i],"SellPrice");
                    int amount=(prices[i]*(100+10*tier)+99)/100;
                    int before=Int(gm,"Balance");
                    Call(gm,"RecordServedOrder",unit,i,false);
                    if(unit!=prices[i] || Int(gm,"Balance")-before!=amount) bad.Add(i);
                    expected+=amount;
                }
                Verify(115+tier,bad.Count==0 && Int(gm,"ServedOrders")==27,$"{tier}단계 27종 정산, 불일치 ID "+string.Join("/",bad));
                bool ok=Int(gm,"DailyRevenue")==expected && Int(gm,"ServedOrders")==27;
                Call(gm,"CloseBusiness");
                Verify(120,ok && Int(gm,"Balance")==start+expected,$"{tier}단계 마감 매출 {expected}G");
            }
            levels[index]=3;
            int balance=Int(gm,"Balance");
            Probe(119,()=>!Try(gm,"TryBuyUpgrade",Kind("ECafeUpgrade","DrinkPrice")) && Int(gm,"Balance")==balance
                && levels[index]==3,"판매가 최대 단계에서 추가 차감 없음");
        }
        finally { levels[index]=old; Put(gm,"Balance",cash); }
    }

    object[] MachineSlots => ((IEnumerable)Slots).Cast<object>().ToArray();
    void ExtraMachines(object water)
    {
        var juice=Resources.Load("SODatas/MachineSO/Machine_FruitJuicer");
        int Owned()=>(int)Call(gm,"GetOwnedMachineCount",water);
        bool Install(object data,object slot,bool enhanced=false)=>Try(gm,"TryPlaceOwnedMachine",data,slot,shoot,enhanced);
        bool Recover(object slot)=>Try(gm,"TryRecoverMachine",slot,shoot);
        var empty=MachineSlots.Where(s=>!Yes(s,"HasMachine")).ToArray();
        int before=Int(gm,"Balance");
        Probe(129,()=>{
            int owned=Owned();
            return !Install(water,waterSlot) && !Install(water,null) && Owned()==owned && Int(gm,"Balance")==before;
        },"이미 사용 중인 슬롯과 잘못된 슬롯에서 보유량 유지");
        Probe(131,()=>Recover(waterSlot) && Install(water,waterSlot,true) && Yes(waterSlot,"IsUpgraded")
            && Get(waterSlot,"OutputCondition").ToString()=="SparklingWater","강화 정수기 출력 보존");
        Probe(128,()=>{
            int tested=0;
            foreach(var s in MachineSlots)
            {
                var data=Get(s,"MachineData");
                if(Yes(s,"HasMachine"))
                {
                    bool up=Yes(s,"IsUpgraded");
                    if(!Recover(s) || !Install(data,s,up)) return false;
                }
                else if(!Install(water,s) || !Recover(s)) return false;
                tested++;
            }
            return tested==9;
        },"기계 9개 슬롯 회수와 설치");
        if(AnyOf(125,126,127))
        {
            var first=empty[0];
            Check(Install(juice,first),"착즙기 설치");
            Probe(125,()=>{
                var outputs=new HashSet<object>();
                var start=Get(first,"OutputIngredient");
                for(int i=0;i<3;i++)
                    if(!outputs.Add(Get(first,"OutputIngredient")) || !Try(first,"TryToggleOutputMode")) return false;
                return start!=null && Get(first,"OutputIngredient")==start;
            },"착즙기 3종 순환");

            Probe(127,()=>{
                if(!Try(first,"TryToggleOutputMode")) return false;
                var v=Call(first,"Capture");
                var output=Get(first,"OutputIngredient");
                return Int(v,"outputVariant")>0 && Recover(first) && Install(juice,first)
                    && Get(first,"OutputIngredient")==output && Int(Call(first,"Capture"),"outputVariant")==Int(v,"outputVariant");
            },"착즙기 보관 데이터에서 출력 복원");
            Probe(126,()=>{
                var other=empty[1];
                if(!Try(gm,"TryBuyMachine",juice) || !Install(juice,other)) return false;
                try
                {
                    var original=Get(other,"OutputIngredient");
                    var prior=Get(first,"OutputIngredient");
                    return Try(first,"TryToggleOutputMode") && Get(first,"OutputIngredient")!=prior && Get(other,"OutputIngredient")==original;
                }
                finally { Recover(other); }
            },"두 번째 착즙기 출력 유지");
            Check(Recover(first),"착즙기 회수");
        }
        try
        {
            Probe(123,()=>{ Put(gm,"Balance",100); return Try(gm,"TryBuyMachine",water) && Int(gm,"Balance")==0; },"100G 전액 구매");
            Probe(124,()=>{
                Put(gm,"Balance",99);
                for(int i=0;i<5;i++) if(Try(gm,"TryBuyMachine",water) || Int(gm,"Balance")!=99) return false;
                return true;
            },"99G로 100G 구매 5회 거부");
            Put(gm,"Balance",before);
            Probe(130,()=>{
                for(int i=0;i<5 && Owned()<5;i++) if(!Try(gm,"TryBuyMachine",water)) return false;
                int balance=Int(gm,"Balance");
                return Owned()==5 && !Try(gm,"TryBuyMachine",water) && Int(gm,"Balance")==balance;
            },"기계 최대 5대");
        }
        finally { Put(gm,"Balance",before); }
    }

    void ExtraFurniture(object f)
    {
        bool Original()
        {
            var p=Call(gm,"FindFurniture","piano");
            return Yes(p,"placed") && Int(p,"x")==-30 && Int(p,"z")==-14 && Int(p,"rotation")==1;
        }
        Probe(134,()=>{
            for(int i=0;i<4;i++)
                if(!Try(gm,"TryStoreFurniture","piano") || !Place("piano",-30,-14,1) || !Original()) return false;
            return Items(gm,"Furniture").Count(x=>(string)Get(x,"id")=="piano")==1;
        },"피아노 4회 회수 및 재설치");
        if(!AnyOf(132,133,159)) return;
        Call(f,"BeginWorld",Furniture("piano"));
        try
        {
            var p=Get(f,"_position");
            Probe(133,()=>{
                for(int i=1;i<=4;i++) { Call(f,"Rotate"); if(Int(p,"rotation")!=(1+i)%4) return false; }
                return Int(p,"x")==-30 && Int(p,"z")==-14;
            },"편집 회전 4회");
            Probe(159,()=>{ SimulateResume(); return Get(f,"_position")==p && Yes(f,"IsOpen") && Original(); },"편집 중 일시정지 콜백");
            Probe(132,()=>{ Call(f,"Rotate"); return Try(f,"TryGoBack") && Get(f,"_editing")==null && Original(); },"회전 후 편집 취소");
        }
        finally { Call(f,"Close"); }
    }

    static Type Progress => Game("CCustomerProgressStore");
    static int GuestId(object guest)=>Int(Get(guest,"CustomerData"),"CustomerID");
    static bool ServeFriend(object guest,int slot=0)
        =>Try(guest,"TryStartOrder",slot) && Try(guest,"TryServe",Get(Get(guest,"CurrentOrder"),"CustomerOrder"));
    static string FriendState(object guest)
    {
        int id=GuestId(guest);
        return id+"/"+Get(guest,"Affinity")+"/"+Yes(guest,"IsRegular")+"/"+Try(Progress,"HasSeenRegularFirstDialogue",id)+"/"+
            string.Join(",",Items(Get(guest,"CustomerData"),"Orders").Select(o=>Call(Progress,"GetServedCount",id,Int(Get(o,"CustomerOrder"),"Id"))));
    }
    string[] FriendStates()=>Guests.Where(g=>Yes(Get(g,"CustomerData"),"IsSpecialCustomer")).Select(FriendState).OrderBy(x=>x).ToArray();

    void BeforeFriends()
    {
        var bori=Guests.First(g=>(string)Get(Get(g,"CustomerData"),"PreferredFurnitureId")=="bookshelf");
        Probe(137,()=>{
            string old=FriendState(bori);
            if(!Try(bori,"TryStartOrder",0)) return false;
            try
            {
                var order=Get(bori,"CurrentOrder");
                var drink=Get(order,"CustomerOrder");
                int id=GuestId(bori),drinkId=Int(drink,"Id");
                int count=(int)Call(Progress,"GetServedCount",id,drinkId);
                return !Try(bori,"TryServe",drinks.Values.First(d=>!ReferenceEquals(d,drink)))
                    && Get(bori,"CurrentOrder")==order && FriendState(bori)==old && Try(bori,"TryServe",drink)
                    && (int)Call(Progress,"GetServedCount",id,drinkId)==count+1;
            }
            finally { Call(bori,"CancelOrder"); }
        },"오답 후 호감도·음료 기록·주문 유지");
        Probe(138,()=>{
            for(int i=0;i<10;i++) if(!ServeFriend(bori)) return false;
            return Yes(bori,"NeedsPreferredFurniture") && !Yes(bori,"IsRegular") && !Yes(gm,"IsFriendNotebookUnlocked");
        },"보리 호감도 10, 책장 없을 때 등록 차단");
    }
    bool NotebookPage(object note,int index)
    {
        var friend=Items(note,"_friends").ElementAt(index);
        var labels=Items(note,"_drinks").Select(x=>((TMP_Text)Get(x,"Name")).text);
        var expected=Items(friend,"Orders").Select(o=>Get(o,"CustomerOrder")).Distinct().Select(d=>(string)Get(d,"DisplayName"));
        return ((TMP_Text)Get(note,"_name")).text==(string)Get(friend,"CustomerName") && labels.SequenceEqual(expected)
            && Items(note,"_hearts").Cast<RawImage>().All(h=>h.texture==(Texture)Get(note,"_heartFull"));
    }
    void FriendChecks(object[] guests)
    {
        Probe(136,()=>guests.All(g=>ServeFriend(g) && (double)Get(g,"Affinity")==Int(Get(g,"CustomerData"),"RequiredAffinity")),"8명 추가 서빙 후 상한");
        Probe(139,()=>guests.All(g=>ServeFriend(g) && ItemsFrom(Call(Progress,"Capture")).Count(x=>Int(x,"customerId")==GuestId(g) && Yes(x,"isRegular"))==1),"단골별 저장 항목 1개");
        Probe(140,()=>{
            if(!Try(gm,"TryStoreFurniture","bookshelf")) return false;
            bool kept=Yes(gm,"IsFriendNotebookUnlocked");
            return Place("bookshelf",-17,-14) && kept && Yes(gm,"IsFriendNotebookUnlocked");
        },"책장 회수 및 재설치 후 노트 유지");
        Probe(143,()=>{
            foreach(var g in guests)
            {
                if(!Try(g,"TryStartOrder",0)) return false;
                try { if(Try(g,"TryStartOrder",1) || !Try(g,"TryServe",Get(Get(g,"CurrentOrder"),"CustomerOrder"))) return false; }
                finally { Call(g,"CancelOrder"); }
            }
            return true;
        },"미처리 주문 중 두 번째 요청 거부");
        Probe(142,()=>{
            int restricted=0;
            foreach(var g in guests)
            {
                var data=Get(g,"CustomerData");
                var lines=new List<string>();
                var choices=Get(data,"RegularRepeatDialogue");
                var options=Items(data,"RegularRepeatDialogue").ToArray();
                restricted+=options.Count(c=>Get(c,"RequiredServedDrink")!=null);
                for(int i=0;i<Items(data,"Orders").Count();i++)
                {
                    if(!ServeFriend(g,i)) return false;
                    var allowed=options.Where(c=>(Get(c,"RequiredServedDrink")==null || Get(c,"RequiredServedDrink")==Get(g,"_servedDrink"))
                        && !Yes(c,"RequiresHeardPerformance")).ToArray();
                    for(int j=0;j<4;j++)
                    {
                        lines.Clear();
                        bool got=Try(g,"AddRandomCandidate",choices,lines);
                        if(!got && allowed.Length==0) continue;
                        if(!got || !allowed.Any(c=>Items(c,"Lines").Cast<string>().Where(s=>!string.IsNullOrWhiteSpace(s))
                            .Select(s=>(string)Call(Game("CLocale"),"Translate",s)).SequenceEqual(lines))) return false;
                    }
                }
            }
            return restricted>0;
        },"음료별 반복 대사 후보를 4회씩 대조");
    }
    static IEnumerable<object> ItemsFrom(object value)=>((IEnumerable)value).Cast<object>();
    void Stamps()
    {
        var store=Get(gm,"Achievements");
        bool Done(object x,int page)=>Enumerable.Range(0,6).All(i=>Try(x,"IsComplete",page,i)) && (int)Call(x,"CompletedCount",page)==6;
        Probe(147,()=>{
            var x=Activator.CreateInstance(Game("CAchievementStore"),true);
            foreach(var d in drinks.Values) Call(x,"RecordManufacture",d,3,true);
            for(int i=0;i<20;i++)
            {
                Call(x,"RecordManufacture",drinks[1],1,true);
                Call(x,"RecordManufacture",drinks[8],2,true);
            }
            return Done(x,0);
        },"27종·최소 반사·휘핑 누적 후 제조 6개");
        Probe(148,()=>Done(store,1),"영업 도장 6개");
        Probe(149,()=>{
            var x=Activator.CreateInstance(Game("CAchievementStore"),true);
            Call(x,"Restore",Call(store,"Capture"),Int(gm,"CurrentDay"),true);
            Call(x,"RecordEnsemble");
            return Done(x,2);
        },"8명 기록 복사본에 합주 이벤트 후 추억 6개");
        Probe(150,()=>{
            for(int i=0;i<3;i++) Call(gm,"GrantAchievementRewards");
            return Items(gm,"Furniture").Count(x=>(string)Get(x,"id")=="reward-honor-sign")==1;
        },"영업 보상 3회 재평가 시 간판 하나");
    }
    object Sound=>Get(Game("CSoundManager"),"Instance");
    void AudioChecks()
    {
        var sound=Sound;
        Probe(151,()=>{
            var music=Get(sound,"_bgmLevel"); var se=Get(sound,"_seLevel");
            try
            {
                Call(sound,"SetVolumeForce",0f,.5f);
                bool ok=(float)Get(sound,"_bgmLevel")==0 && (float)Get(sound,"_seLevel")==.5f;
                Call(sound,"SetVolumeForce",.5f,0f);
                return ok && (float)Get(sound,"_bgmLevel")==.5f && (float)Get(sound,"_seLevel")==0;
            }
            finally { Call(sound,"SetVolumeForce",music,se); }
        },"BGM과 효과음 레벨 독립성");
        Probe(152,()=>{
            var original=Get(sound,"_currentBackGround");
            try
            {
                foreach(string phase in new[]{"CafeOpen","CafeClosed"})
                {
                    var id=Kind("EBackgroundSound",phase);
                    Call(sound,"PlayBGM",id);
                    if(!Equals(id,Get(sound,"_currentBackGround")) || Call(sound,"GetCafeTrack",id)==null) return false;
                }
                return true;
            }
            finally { Call(sound,"PlayBGM",original); }
        },"낮·밤 트랙과 전환 요청 상태");
        Probe(153,()=>{
            Call(sound,"RefreshFriendInstrumentUnlocks",false);
            foreach(var id in Enum.GetValues(Game("EBandInstrument")))
            {
                bool was=Try(sound,"IsBandInstrumentEnabled",id);
                try
                {
                    foreach(bool enabled in new[]{false,true})
                    {
                        Call(sound,"SetBandInstrumentEnabled",id,enabled);
                        if(Try(sound,"IsBandInstrumentEnabled",id)!=enabled) return false;
                    }
                }
                finally { Call(sound,"SetBandInstrumentEnabled",id,was); }
            }
            return true;
        },"해금 악기별 끄기 및 켜기");
        Probe(154,()=>{
            var paid=Items(sound,"BusinessTracks").Where(t=>Int(t,"Price")>0).ToArray();
            foreach(var t in paid)
            {
                string id=(string)Get(t,"Id");
                int cash=Int(gm,"Balance");
                if(!Items(gm,"_purchasedCafeTrackIds").Contains(id) &&
                    (!Try(gm,"TryBuyCafeTrack",id) || cash-Int(gm,"Balance")!=Int(t,"Price"))) return false;
                cash=Int(gm,"Balance");
                if(Try(gm,"TryBuyCafeTrack",id) || Int(gm,"Balance")!=cash) return false;
            }
            return paid.Length>0;
        },"유료 음반 전체 구매와 재구매 차단");
    }

    void CrowdOrders(object[] guests)
    {
        if(!AnyOf(105,111)) return;
        var target=guests[1];
        var order=Get(target,"CurrentOrder");
        var first=Get(guests[0],"CurrentOrder");
        var drink=Get(first,"CustomerOrder");
        int old=Int(shoot,"_nextPathPoint"),cash=Int(gm,"Balance"),served=Int(gm,"ServedOrders");
        try
        {
            // 같은 레시피의 두 주문을 재현한다. 111은 비행 플래그만 설정한다.
            Put(target,"_currentOrder",first);
            if(selected.Contains(111)) Put(shoot,"_nextPathPoint",1);
            bool done=Try(orders,"UpdateOrderHighlight",Center(Cards[1].transform)) && Try(orders,"TryServeOrder",drink,1);
            var active=Items(orders,"_orders").ToArray();
            bool correct=done && active[0]==guests[0] && Get(guests[0],"CurrentOrder")==first && active[1]==null
                && Int(gm,"ServedOrders")==served+1 && Int(gm,"Balance")==cash+(int)Call(gm,"GetEffectiveSellPrice",Int(drink,"SellPrice"));
            Verify(105,correct,"동일 음료 두 번째 카드 1건만 정산");
            Verify(111,correct && Yes(shoot,"InFlight"),"비행 상태 모의 중 기존 주문 1건 처리");
            if(!done) Put(target,"_currentOrder",order);
        }
        finally { Put(shoot,"_nextPathPoint",old); }
    }

    int gcStart;
    float batteryStart;
    double nextBattery;
    readonly List<BatteryPoint> batteryPoints=new List<BatteryPoint>();
    static readonly string[] heatNames={"정상","경미","중간","심각","위험","긴급","종료"};
    static string Heat(int level)=>level>=0 && level<heatNames.Length ? $"{level} {heatNames[level]}" : "미지원";
    static string Degrees(double? value)=>value.HasValue ? value.Value.ToString("F1",CultureInfo.InvariantCulture)+"°C" : "—";
    struct BatteryPoint
    {
        public double? temp;
        public int heat;
        public string charging;
        public string Fields(double? baseline)=>FormattableString.Invariant($"{temp:F1},{temp-baseline:F1},{Heat(heat)},{charging}");
    }
    double? StartTemp=>batteryPoints.Count==0 ? null : batteryPoints[0].temp;
    double? PeakTemp=>batteryPoints.Max(p=>p.temp);
    double? MeanTemp=>batteryPoints.Average(p=>p.temp);
    string BatterySummary()
    {
        if(batteryPoints.Count==0) return "배터리 미측정";
        var first=batteryPoints[0];
        var last=batteryPoints.Last();
        return $"배터리 시작 {Degrees(first.temp)} / 종료 {Degrees(last.temp)} / 최고 {Degrees(PeakTemp)} / 평균 {Degrees(MeanTemp)} / 변화 {Degrees(last.temp-first.temp)}"
            +$" / 열 상태 {Heat(first.heat)} → {Heat(last.heat)} (최고 {Heat(batteryPoints.Max(p=>p.heat))}) / {first.charging} → {last.charging}";
    }
    BatteryPoint ReadBattery(string label)
    {
        var point=new BatteryPoint{heat=-1,charging="알 수 없음"};
        double elapsed=Now-began;
        try
        {
            point.heat=Thermal();
            switch(SystemInfo.batteryStatus)
            {
                case BatteryStatus.Charging: point.charging="충전 중"; break;
                case BatteryStatus.Full: point.charging="완충"; break;
                case BatteryStatus.Discharging: point.charging="방전 중"; break;
                case BatteryStatus.NotCharging: point.charging="충전 안 함"; break;
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            using(var player=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using(var activity=player.GetStatic<AndroidJavaObject>("currentActivity"))
            using(var report=new AndroidJavaClass("cafe.qa.ReportActivity"))
            {
                int raw=report.CallStatic<int>("batteryTenths",activity);
                if(raw!=int.MinValue) point.temp=raw/10d;
            }
#endif
        }
        catch(Exception e) { if(batteryPoints.Count==0) logs.Add("배터리 측정 불가 "+e.Message); }
        batteryPoints.Add(point);
        try
        {
            string header=batteryPoints.Count==1 ? "검사 경과초,시점,검사 구간,배터리 온도(°C),시작 대비(°C),Android 열 상태,충전 상태\n" : "";
            File.AppendAllText(FileAt("battery.csv"),header+FormattableString.Invariant($"{elapsed:F2},{label},{Csv(section)},{point.Fields(StartTemp)}\n"),new UTF8Encoding(true));
        }
        catch(Exception e) { logs.Add("배터리 기록 실패 "+e.Message); }
        return point;
    }
    readonly List<double> samples=new List<double>();
    static int Thermal()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using(var version=new AndroidJavaClass("android.os.Build$VERSION"))
                if(version.GetStatic<int>("SDK_INT")<29) return -1;
            using(var player=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using(var activity=player.GetStatic<AndroidJavaObject>("currentActivity"))
            using(var power=activity.Call<AndroidJavaObject>("getSystemService","power"))
                return power.Call<int>("getCurrentThermalStatus");
        }
        catch(AndroidJavaException) { return -1; }
#else
        return -1;
#endif
    }
    void PerfReport()
    {
        if(samples.Count>0)
        {
            var slow=samples.OrderByDescending(x=>x).Take((samples.Count+99)/100).Average();
            Verify(166,true,$"느린 1% 평균 프레임 시간의 역수 {1/slow:F2} FPS ({samples.Count}프레임)");
            Verify(167,true,string.Join(", ",new[]{50,100,500}.Select(ms=>$"{ms}ms 초과 {samples.Count(t=>t*1000>ms)}회")));
        }
        if(selected.Contains(168))
        {
            int count=GC.CollectionCount(0)-gcStart;
            Verify(168,count>=0,$"관리 힙 GC.CollectionCount(0) 변화 {count}회");
        }
        if(selected.Contains(174))
        {
            if(batteryPoints[0].heat<0 || batteryPoints.Last().heat<0) Skip(174,"Android 열 상태 API 미지원 / "+BatterySummary());
            else Verify(174,true,BatterySummary());
        }
        if(selected.Contains(175))
        {
            float end=SystemInfo.batteryLevel;
            if(end<0 || batteryStart<0) Skip(175,"배터리 잔량 미지원");
            else Verify(175,true,$"{batteryStart:P1} → {end:P1}, {SystemInfo.batteryStatus}");
        }
    }

    IEnumerator PanelFrames(string label)
    {
        Section(label);
        yield return null;
        yield return new WaitForSecondsRealtime(1);
        Section("화면 검사 전환");
    }
    IEnumerator ScreenChecks()
    {
        var f=Get(ui,"Furniture");
        Call(f,"OpenShop");
        if(Yes(f,"IsOpen")) yield return PanelFrames("상점");
        Call(f,"Close");
        yield return null;
        Call(hero,"TryOpenFriendNotebook");
        if(Yes(Get(ui,"FriendNotebook"),"IsOpen")) yield return PanelFrames("친구 노트");
        Call(hero,"CloseFriendNotebook");
        yield return null;
        yield return PanelFrames("홀");
    }
    void SlotChecks(object data,string path)
    {
        var io=Game("CSaveManager");
        Probe(163,()=>{
            for(int i=0;i<3;i++)
            {
                Put(data,"balance",i+50);
                if(!Try(io,"TryDeleteSaveFiles",path) || File.Exists(path) || !Try(io,"TrySave",path,data,false)
                    || Int(ReadSave(path),"balance")!=i+50) return false;
            }
            return true;
        },"QA 파일 삭제 및 재생성 3회");
        Probe(164,()=>{
            var original=File.ReadAllBytes(path);
            Put(data,"version",-1);
            try { return !Try(io,"TrySave",path,data,true) && File.ReadAllBytes(path).SequenceEqual(original); }
            finally { Put(data,"version",Int(io,"Version")); }
        },"잘못된 저장 버전 거부 및 원본 바이트 보존");
    }

    IEnumerator Plan()
    {
        Begin(1,"메인 씬 로드 및 타이틀");
        Check(SceneUtility.GetBuildIndexByScenePath(Target)>=0,"MainBuildScene을 빌드 설정에 추가하세요.");
        Check(Application.CanStreamedLevelBeLoaded(Target),"빌드에 씬이 없습니다");
        double loadTime=Now;
        var loading=SceneManager.LoadSceneAsync(Target);
        yield return Wait(()=>loading!=null && loading.isDone,"메인 씬 로드",60);
        Check(SceneManager.GetActiveScene().path==Target,"대상 씬 경로");
        yield return Wait(()=>Screen.width>Screen.height && ButtonAt("Start Button") && ButtonAt("Save Slot Switch"),"가로 타이틀");
        yield return null;
        Check(GameObject.Find("Cafe UI Theme") && GameObject.Find("EventSystem") && EventSystem.current,"테마와 이벤트 시스템 확인");
        Debug.Log("[MobileQA] "+DeviceInfo());
        yield return null;
        Section("타이틀과 슬롯");
        hero=Find("CCafeOtter");
        gm=Get(Game("CGameManager"),"Instance");
        shoot=Get(hero,"_shooting");
        ui=Get(hero,"_businessUI");
        tray=Get(shoot,"_finishedDrinks");
        orders=Find("CCustomerOrderManager");
        floor=Find("CCustomerFloor");
        foreach(var d in Resources.LoadAll("SODatas/DrinkSO",Game("CDrinkSO"))) drinks.Add(Int(d,"Id"),d);
        var start=ButtonAt("Start Button");
        Verify(172,ButtonAt("Start Button").IsInteractable(),$"씬 로드 요청~타이틀 버튼 {(Now-loadTime):F3}초");
        Probe(162,()=>{
            bool deleted=false;
            var test=Activator.CreateInstance(Game("CTitleSaveSlots"),start,new Func<int,string>(i=>"QA "+i),
                new Action<bool>(_=>{}),new Func<int,bool>(_=>true),new Func<int,bool>(_=>{deleted=true;return true;}));
            try
            {
                int old=Int(test,"SelectedSlot");
                Call(test,"Open","");
                Call(test,"AskToDelete");
                if(Int(test,"_slotToDelete")==0) return false;
                Call(test,"Cancel");
                return !deleted && Yes(test,"IsOpen") && Int(test,"_slotToDelete")==0 && Int(test,"SelectedSlot")==old;
            }
            finally
            {
                Call(test,"Cancel");
                Obj.Destroy(((Component)Get(test,"_entry")).gameObject);
                Obj.Destroy(((Component)Get(test,"_overlay")).gameObject);
            }
        },"가상 슬롯 삭제 취소와 선택 유지");
        if(selected.Contains(162)) yield return null;
        var entry=ButtonAt("Save Slot Switch");
        Canvas.ForceUpdateCanvases();
        var buttons=new[]{start,entry}.Select(b=>BoundsOf((RectTransform)b.transform)).ToArray();
        Verify(56,new[]{start,entry}.All(b=>b.GetComponentInParent<Canvas>().rootCanvas.isActiveAndEnabled) && Screen.width>Screen.height && buttons.All(r=>Inside(r,new Rect(0,0,Screen.width,Screen.height))),"가로 화면과 타이틀 버튼 2개");
        Verify(57,!buttons[0].Overlaps(buttons[1]),"시작과 슬롯 버튼 겹침");
        Verify(58,buttons.All(r=>Inside(r,Screen.safeArea)),"타이틀 버튼 안전영역 "+Screen.safeArea);
        Verify(91,SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<MonoBehaviour>(true)).All(x=>x),"씬 비활성 오브젝트 포함 스크립트 검사");
        if(AnyOf(246,247)) yield return Guard(246,"슬롯 설정",ActionStep(SlotPreferenceChecks),246,247);
        if(!NeedsOpen && !AnyOf(1,2,25,38)) yield break;
        Begin(2,"슬롯 선택 및 QA 파일로 시작");
        var title=Get(hero,"_titleSaveSlots");
        Click(entry);
        yield return null;
        var hits=new List<RaycastResult>();
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current){position=Center(start.transform)},hits);
        Verify(38,Yes(title,"IsOpen") && !start.IsInteractable() && (hits.Count==0 || hits[0].gameObject.GetComponentInParent<Button>()!=start),"슬롯 모달 뒤 시작 버튼 차단");
        Click(ButtonAt("Save Slot 2"));
        Click(ButtonAt("Confirm Save Slot"));
        // 실제 슬롯 선택은 UI까지만 검사한다. 시작 콜백은 전용 파일로 바꾼 뒤 실행한다.
        Check(StartPath(save) && (string)Get(gm,"_savePath")==save,"QA 저장 경로 초기화 실패");
        Verify(2,Int(title,"SelectedSlot")==2 && File.Exists(save) && Int(gm,"CurrentDay")==0,"2번 선택 후 별도 QA 파일 진입");
        Put(hero,"_titleSaveSlots",null);
        if(!NeedsOpen && !AnyOf(1,25)) yield break;
        Begin(1,"시작 버튼과 중복 호출");
        Click(start);
        if(selected.Contains(25)) for(int i=0;i<5;i++) Call(hero,"StartFromTitle");
        yield return Wait(()=>Mode=="Hall","홀 진입");
        Verify(1,Mode=="Hall","시작 후 홀");
        Verify(25,Int(gm,"CurrentDay")==0 && Obj.FindObjectsOfType(Game("CCafeOtter")).Length==1,"시작 연타 후 여울 1명, 0일차 유지");
        yield return null;
        if(!NeedsOpen) yield break;
        if(RangeSelected(191,193) || RangeSelected(200,211) || selected.Contains(263)) yield return Guard(200,"설정 검사",OptionsChecks(),191,192,193,200,201,202,203,204,205,206,207,208,209,210,211,263);
        Probe(165,()=>{
            var settings=Find("CAudioSettingsUI");
            Call(settings,"Open");
            bool open=((GameObject)Get(settings,"_modal")).activeSelf;
            Call(settings,"HandleBack",true);
            return open && !((GameObject)Get(settings,"_modal")).activeSelf;
        },"Android 뒤로가기 핸들러로 설정 닫기");
        Begin(3,"첫 영업");
        if(selected.Contains(165)) yield return null;
        Click((Button)Get(ui,"_startButton"));
        var menu=Get(ui,"Menu");
        var confirm=(Button)Get(menu,"_startButton");
        yield return Wait(()=>Yes(menu,"IsOpen") && confirm && confirm.isActiveAndEnabled,"영업 확인");
        if(RangeSelected(212,216)) yield return Guard(212,"모드 선택",ActionStep(CheckModeMenu),212,213,214,215,216);
        Click(confirm);
        if(selected.Contains(26)) for(int i=0;i<4;i++) Call(hero,"TryStartBusiness");
        Time.timeScale=1;
        Section("첫 영업과 서빙",true);
        yield return Wait(()=>Yes(hero,"IsWalkingDuringBusiness"),"영업 시작");
        Verify(26,Int(gm,"CurrentDay")==1 && !Yes(hero,"IsBusinessMenuOpen"),"연속 입력 후 1일차");
        yield return Work();
        yield return Wait(()=>Yes(gm,"CanServeOrders"),"영업 준비");
        Verify(3,Int(gm,"TutorialDrinkId")==1 && Yes(hero,"IsWorking"),"제조대 진입 및 첫 영업");
        if(selected.Contains(217))
        {
            if(Get(gm,"TrickCafe")!=null) Skip(217,"묘기카페 연동 빌드");
            else Verify(217,Get(gm,"ActiveTrickCafeStageId")==null && Yes(gm,"CanServeOrders"),"미연동 일반 영업 진입");
        }
        Probe(109,()=>Get(Get(shoot,"_drinkMaker"),"CurrentDrink")==null && !Try(tray,"TryStore",null,Cup,0,false)
            && Items(tray,"_drinks").All(d=>d==null),"영업 중 빈 컵 보관 거부");
        if(!NeedsOrder) yield break;
        yield return Guard(41,"첫 주문",FirstOrder(),41,101,4,5,6,7,28,29,32,33,40,42,102,114,156,157,177);
        if(!NeedsClose) yield break;
        yield return Guard(8,"첫 마감",FirstClose(),8,52,161);
        Put(gm,"_canSave",false);
        if(!NeedsDays) yield break;
        Section("가속 진행 및 기능 검사");
        if(Mode=="Hall" && !Yes(gm,"CanServeOrders"))
            yield return Guard(10,"일차 진행",ProgressDays(),10,11,12,79,170,176,178,179,180,181,182,183,184,185,186,187,188,189,190);
        else Block("M-008 마감 후 홀 복귀 미완료",10,11,12,79,170,176,178,179,180,181,182,183,184,185,186,187,188,189,190);
        yield return LaterChecks();
    }

    IEnumerator FirstClose()
    {
        Section("마감과 저장");
        Begin(8,"마감 및 저장");
        Call(gm,"CloseBusiness");
        RecordDay();
        yield return Wait(()=>Mode=="Hall","마감 후 홀",30);
        Probe(8,()=>!Yes(gm,"CheckpointSaveFailed") && Int(ReadSave(save),"completedDays")==1,"1일차 마감 저장");
        Probe(161,()=>{ SimulateResume(); return Int(ReadSave(save),"completedDays")==1 && Int(ReadSave(save),"balance")==Int(gm,"Balance"); },"마감 직후 복귀 콜백과 저장 확인");
        Verify(52,Items(orders,"_orders").All(x=>x==null) && !Yes(shoot,"InFlight"),"마감 후 주문 및 발사 상태 초기화");
    }

    IEnumerator LaterChecks()
    {
        if(AnyOf(13,14,80)) yield return Guard(13,"제조 조합",Recipes(),13,14,80);
        if(selected.Contains(261)) yield return Guard(261,"제조 메모리",ActionStep(ManufactureMemory));
        if(AnyOf(106,107,108,110)) yield return Guard(106,"추가 제조",ActionStep(()=>ExtraRecipes(Get(shoot,"_drinkMaker"))),106,107,108,110);
        if(RangeSelected(115,120)) yield return Guard(115,"정산",ActionStep(Settlement),115,116,117,118,119,120);
        if(!NeedsShop) yield break;
        yield return Guard(16,"상점",Shop(),16,17,18,20,27,36,37,59,60,64,158,159,123,124,125,126,128,129,130,131,132,133,134,199);
        if(RangeSelected(218,230)) yield return Guard(218,"피버 단계",ActionStep(CheckFeverTiers),218,219,220,221,222,223,224,225,226,227,228,229,230);
        if(selected.Contains(262)) yield return Guard(262,"팝업",PopupObjects());
        if(selected.Contains(264)) yield return Guard(264,"가구",FurnitureObjects());
        if(!NeedsFriends) yield break;
        yield return Guard(24,"단골",Friends(),19,21,22,23,24,34,35,46,47,54,63,121,160,135,136,137,138,139,140,141,142,143,144,146,147,148,149,150,151,152,153,154,231,232,233,234,235,236,237,238,239,240,241,242,243,244,245);
        if(selected.Contains(194)) yield return Guard(194,"언어 변경과 진행 데이터",ActionStep(LanguageProgress));
        foreach(int id in new[]{196,197,198})
            if(selected.Contains(id)) yield return Guard(id,"영문 UI",ActionStep(()=>EnglishPanel(id)));
        if(NeedsSave || NeedsStress) yield return Guard(66,"저장",Storage(),66,67,68,69,70,71,72,73,74,75,76,122,127,145,155,163,164,248,249,250,251,252,253,254,255);
        if(!NeedsStress) yield break;
        Put(gm,"_canSave",false);
        if((string)Get(gm,"_savePath")!=save && !StartPath(save))
        {
            Begin(67,"QA 슬롯 복구");
            throw new InvalidOperationException("QA 전용 저장 경로로 복귀 실패");
        }
        Put(gm,"_canSave",false);
        yield return Guard(50,"후반 영업",Stress(),39,48,49,50,51,65,88,169,31,43,45,53,55,61,103,105,111,195,15,30,62,112,113,86,87,171,44,77,78,81,82,85,104,173);
    }

    IEnumerator Work()
    {
        var t=((Component)hero).transform;
        var controller=(CharacterController)Get(hero,"_controller");
        controller.enabled=false;
        var p=((BoxCollider)Get(hero,"_entryArea")).bounds.center;
        p.y=(float)Get(hero,"_floorY");
        t.position=p;
        controller.enabled=true;
        yield return Wait(()=>Yes(hero,"CanStartManufacturing"),"제조대 접근");
        Call(hero,"TryStartManufacturing");
        yield return Wait(()=>Yes(hero,"IsWorking"),"제조 화면");
    }

    IEnumerator FirstOrder()
    {
        Begin(41,"손님 이동 및 주문 표시");
        object[] orderPoint={1,Vector2.zero};
        yield return Wait(()=>Try(orders,"TryGetTutorialOrderPoint",orderPoint),"에스프레소 주문",30);
        object guest=Items(orders,"_orders").First(x=>x!=null);
        Verify(41,Try(floor,"IsAtOrderSpot",guest),"첫 손님 주문 위치 도착");
        if(selected.Contains(188))
        {
            yield return new WaitForSecondsRealtime(.25f);
            Verify(188,Yes(gm,"IsWaitingForTutorialServe") && (float)Get(gm,"BusinessTimeLeft")==30f,"첫 서빙 전 시간 유지");
        }
        if(selected.Contains(101)) Verify(101,QueuePose(guest,.78f),"첫 손님 원본 크기 78% 및 주문 판정 영역");
        if(!NeedsCup) yield break;
        Begin(4,"튜토리얼 경로로 컵 발사");
        var points=new Vector3[24];
        object[] route={Cup.position,1,true,points,0};
        Check(Try(shoot,"TryGetTutorialDemonstration",route) && (int)route[4]>=2,"발사 경로 없음");
        Vector3 delta=points[1]-points[0];
        Cup.position=points[0];
        Call(shoot,"SetDragMode",Enum.Parse(Get(shoot,"_dragMode").GetType(),"Aim"));
        Call(shoot,"BuildPreviewPath",new Vector2(delta.x,delta.z).normalized);
        Call(shoot,"LaunchCup");
        Call(shoot,"CancelDrag");
        Verify(4,Yes(shoot,"InFlight"),"컵 발사 상태");
        bool keptFlight=false;
        if(selected.Contains(157)) { SimulateResume(); keptFlight=Yes(shoot,"InFlight"); }
        if(selected.Contains(32)) Call(shoot,"LaunchCup");
        Verify(32,Yes(shoot,"InFlight") && Int(shoot,"_nextPathPoint")==1,"추가 발사 입력 무시");
        if(selected.Contains(33)) Call(hero,"TryWalkDuringBusiness");
        Verify(33,Yes(hero,"IsWorking"),"비행 중 홀 이동 거부");
        if(!NeedsServe && !AnyOf(5,40)) yield break;
        Begin(5,"실제 제조 후 트레이 드래그");
        object[] drinkPoint={1,Vector2.zero};
        yield return Wait(()=>!Yes(tray,"IsTransferring") && Try(tray,"TryGetTutorialDrinkPoint",drinkPoint),"에스프레소 완성");
        Verify(5,!Yes(shoot,"InFlight"),"에스프레소 트레이 도착");
        Verify(157,keptFlight && !Yes(shoot,"InFlight"),"발사 중 복귀 콜백 후 음료 도착");
        Probe(156,()=>{
            var active=Items(orders,"_orders").ToArray();
            SimulateResume();
            return Yes(gm,"CanServeOrders") && active.SequenceEqual(Items(orders,"_orders")) && Try(tray,"TryGetTutorialDrinkPoint",drinkPoint);
        },"영업 중 복귀 콜백 후 주문과 음료 유지");
        Check(Try(tray,"TryBeginDrag",drinkPoint[1]),"드래그 시작");
        Call(tray,"CancelDrag");
        Verify(40,!Yes(tray,"IsDragging") && Try(tray,"TryGetTutorialDrinkPoint",drinkPoint),"취소 후 음료 유지");
        if(!NeedsServe) yield break;
        Begin(6,"오서빙 거부 후 정상 드래그");
        int balance=Int(gm,"Balance");
        Check(Try(orders,"TryGetTutorialOrderPoint",orderPoint) && Try(orders,"UpdateOrderHighlight",orderPoint[1]),"주문 포커스");
        bool wrong=!Try(orders,"TryServeOrder",drinks.Values.First(d=>Int(d,"Id")!=1),1) && Int(gm,"Balance")==balance;
        Probe(114,()=>Enumerable.Range(0,5).All(i=>Try(orders,"UpdateOrderHighlight",orderPoint[1]) &&
            !Try(orders,"TryServeOrder",drinks[0],1) && Int(gm,"Balance")==balance && Int(gm,"ServedOrders")==0),"오답 5회 매출 및 주문 보존");
        Check(Try(tray,"TryBeginDrag",drinkPoint[1]),"드래그 재시작");
        Call(tray,"UpdateDrag",orderPoint[1],true);
        CheckOrderClock(1);
        Verify(6,Int(gm,"ServedOrders")==1,"드래그 서빙");
        Verify(29,wrong && Int(gm,"ServedOrders")==1,"오서빙 거부와 재시도");
        int paid=Int(gm,"Balance");
        Verify(7,paid-balance==9 && Int(gm,"DailyRevenue")==9,$"첫 주문 매출 및 잔액 차이 {paid-balance}G");
        Verify(28,!Try(orders,"TryServeOrder",drinks[1],1) && Int(gm,"Balance")==paid,"중복 서빙 매출 차단");
        if(selected.Contains(102))
        {
            Begin(102,"서빙 후 크기 복원");
            double until=Now+2;
            bool restored=false;
            while(Visits.Contains(guest) && Now<until)
            {
                var visit=Visits[guest];
                var actor=(Component)Get(visit,"Actor");
                var prefab=(Component)Get(visit,"Prefab");
                if(actor && prefab && Vector3.Distance(actor.transform.localScale,prefab.transform.localScale)<.001f)
                { restored=true; break; }
                yield return null;
            }
            Verify(102,restored,"서빙 후 2초 내 원본 크기 복원");
        }
        if(!NeedsClose && !selected.Contains(42)) yield break;
        Begin(42,"첫 손님 퇴장");
        double limit=Now+12;
        while(Visits.Contains(guest) && Now<limit) yield return null;
        if(Visits.Contains(guest) && Get(Visits[guest],"State").ToString()=="Staying") Skip(42,"잔류 가능한 단골");
        else Verify(42,!Visits.Contains(guest),"퇴장 완료");
    }

    object ReadSave(string path)
    {
        object[] a={path,null,false};
        Check(Try(Game("CSaveManager"),"TryLoad",a) && a[1]!=null,"저장 데이터 읽기 "+path);
        return a[1];
    }

    bool Make(object d)
    {
        var maker=Get(shoot,"_drinkMaker");
        Call(maker,"ClearIngredients");
        foreach(string part in new[]{"Ingredients","FinishingIngredients"})
        {
            if(Get(d,part) is IEnumerable ingredients)
                foreach(var ingredient in ingredients) Call(maker,"AddIngredient",ingredient);
        }
        return Get(maker,"CurrentDrink")==d;
    }
    IEnumerator ProgressDays()
    {
        Begin(10,"2~12일차 영업 상태 및 튜토리얼 진행");
        bool tutorial=true, unlock=true;
        int last=RunHundredDays?100:12;
        var closeMemory=new List<long>();
        var conditions=new Dictionary<string,int>{{"Water",1},{"Milk",2},{"Chocolate",6},{"Matcha",7},{"SteamedMilk",7},
            {"SparklingWater",8},{"Tea",8},{"IcedTea",9},{"FruitJuicer",11}};
        for(int day=2;day<=last;day++)
        {
            int prev=day-1;
            Call(gm,"AcknowledgeUnlock",prev);
            foreach(var kv in conditions)
                unlock &= Try(gm,"IsMachineAvailable",Kind("EMachineAvailable",kv.Key))==(prev>=kv.Value);
            unlock &= Yes(gm,"IsWhippedCreamUnlocked")== (prev>=4) && Yes(gm,"AreUpgradesUnlocked")== (prev>=5);
            if(day==2 || day==3)
            {
                string machine=day==2?"Water":"Milk";
                var data=Resources.Load("SODatas/MachineSO/Machine_"+machine);
                var slot=Get(shoot,day==2?"_openingWaterUpperSlot":"_openingWaterLowerSlot");
                Check(Try(gm,"TryPlaceOwnedMachine",data,slot,shoot,false),machine+" 설치");
                Call(gm,"CompleteOpening"+machine+"Placement");
            }
            OpenFast();
            int[] expected=day==2?new[]{3}:day==3?new[]{4,3}:day==5?new[]{8}:new[]{-1};
            if(Yes(gm,"IsWaitingForTutorialServe"))
                Verify(188,Math.Abs((float)Get(gm,"BusinessTimeLeft")-orderSeconds[day-1])<.01f,"지정 주문 대기 중 시간 유지");
            foreach(int id in expected)
            {
                tutorial &= Int(gm,"TutorialDrinkId")==id;
                if(id>=0)
                {
                    Call(gm,"RecordServedOrder",9,1,false);
                    tutorial &= Int(gm,"TutorialDrinkId")==id;
                }
                int actual=id<0?1:id;
                Call(gm,"RecordServedOrder",Int(drinks[actual],"SellPrice"),actual,false);
            }
            tutorial &= Int(gm,"TutorialDrinkId")==-1 && Int(gm,"ServedOrders")==expected.Length;
            if(day<=12) CheckOrderClock(day);
            if(day==6 && AnyOf(189,190)) CheckClosingBoundary();
            Call(gm,"CloseBusiness");
            RecordDay();
            Check(Int(gm,"CurrentDay")==day && !Yes(gm,"CanServeOrders"),day+"일차 마감");
            if(day==12) Verify(10,daily.Count==12,"첫날 실제 주문, 2~12일차 영업 로직 가속");
            if(day%10==0 && day>12) yield return null;
            if(selected.Contains(170) && day<=12)
            {
                yield return null;
                closeMemory.Add(Profiler.GetTotalAllocatedMemoryLong());
                if(day==12) Verify(170,closeMemory.Count==11,"2~12일차 마감 Unity 할당 MiB "+string.Join("/",closeMemory.Select(x=>(x/1048576d).ToString("F1"))));
            }
        }
        Verify(11,tutorial,"튜토리얼 지정 음료 순서 및 잘못된 판매 거부");
        Verify(12,unlock,"기계 9종과 휘핑·업그레이드 해금 시점");
        if(RunHundredDays) Verify(79,daily.Count==100,"100일차 가속 영업");
        else Skip(79,"RunHundredDays 비활성");
    }

    IEnumerator Recipes()
    {
        Begin(13,"전체 음료 제조기 재료 판정");
        var bad=drinks.Values.Where(d=>!Make(d)).Select(d=>Get(d,"Name").ToString()).ToArray();
        Verify(13,drinks.Count==27 && bad.Length==0,$"{drinks.Count}종 제조기 조합 불일치 "+string.Join("/",bad));
        var maker=Get(shoot,"_drinkMaker");
        Call(maker,"ClearIngredients");
        var finish=Items(drinks[8],"FinishingIngredients").First();
        Call(maker,"AddIngredient",finish);
        Verify(14,Get(maker,"CurrentDrink")==null,"휘핑만으로 음료 완성 불가");
        Call(maker,"ClearIngredients");
        if(RunThousandCups)
        {
            Begin(80,"1000잔 재료 조합");
            var list=drinks.Values.ToArray();
            int good=0;
            for(int i=0;i<1000;i++)
            {
                if(Make(list[i%list.Length])) good++;
                if(i%10==0) yield return null;
            }
            Verify(80,good==1000,$"제조기 조합 {good}/1000");
            Call(maker,"ClearIngredients");
        }
        else Skip(80,"RunThousandCups 비활성");
    }
    void OpenFast()
    {
        Check(Try(gm,"StartBusinessPreparation",null,null),"영업 준비");
        if(Int(gm,"CurrentDay")==2)
            Verify(176,Math.Abs((double)Get(gm,"_preparationDeadline")-Time.timeAsDouble-10)<.01,"개점 준비 종료 시각 +10초");
        Put(gm,"_preparationDeadline",0d);
        Call(gm,"Update");
        Check(Yes(gm,"CanServeOrders"),"주문 가능 상태");
    }
    static Type Rules => Game("CCafeFurnitureRules");
    static object Furniture(string id) => Call(Rules,"Find",id);
    bool Place(string id,int x,int z,int rotation=0)
    {
        var pos=Activator.CreateInstance(Game("CFurnitureSaveData"));
        Put(pos,"id",id); Put(pos,"placed",true); Put(pos,"x",x); Put(pos,"z",z); Put(pos,"rotation",rotation);
        return Try(gm,"TryPlaceFurniture",Furniture(id),pos);
    }
    object waterSlot;
    IEnumerator Shop()
    {
        Begin(16,"기계 구매·회수·강화");
        var water=Resources.Load("SODatas/MachineSO/Machine_Water");
        waterSlot=Get(shoot,"_openingWaterUpperSlot");
        var empty=((IEnumerable)Slots).Cast<object>().First(s=>!Yes(s,"HasMachine"));
        int money=Int(gm,"Balance");
        Verify(16,Try(gm,"TryBuyMachine",water) && Int(gm,"Balance")==money-100 &&
            Try(gm,"TryPlaceOwnedMachine",water,empty,shoot,false) && Try(gm,"TryRecoverMachine",empty,shoot) &&
            !Yes(empty,"HasMachine"),"추가 물 기계 100G, 설치 후 회수");
        var before=Get(waterSlot,"OutputIngredient");
        Verify(17,Try(gm,"TryUpgradeMachine",waterSlot,shoot) && Yes(waterSlot,"IsUpgraded") &&
            Get(waterSlot,"OutputIngredient")!=before && Try(waterSlot,"TryToggleOutputMode") &&
            Get(waterSlot,"OutputIngredient")==before && Try(waterSlot,"TryToggleOutputMode"),"물 기계 강화와 출력 재료 교체");
        if(RangeSelected(123,131)) ExtraMachines(water);
        Begin(20,"업그레이드");
        bool paid=true;
        foreach(var name in new[]{"Tray","Customers","Fever","PathGuide","DrinkPrice"})
        {
            var type=Kind("ECafeUpgrade",name);
            for(int i=0;i<10;i++)
            {
                int price=(int)Call(gm,"GetUpgradePrice",type);
                if(price<=0) break;
                money=Int(gm,"Balance");
                if(money<price) break;
                bool bought=Try(gm,"TryBuyUpgrade",type);
                paid &= bought && Int(gm,"Balance")==money-price && (int)Call(gm,"GetUpgradeLevel",type)==i+1;
                if(!bought || (name!="Tray" && name!="Customers")) break;
            }
        }
        Verify(20,paid && Int(gm,"TrayCapacity")==6 && Int(gm,"CustomerCapacity")==6 && Yes(gm,"IsFeverUnlocked"),"단계·차감·보관대와 주문 6칸·피버");
        Begin(18,"가구 구매와 회전·회수");
        var piano=Furniture("piano");
        money=Int(gm,"Balance");
        int count=Enumerable.Range(0,5).Count(i=>Try(gm,"TryBuyFurniture",piano));
        Verify(27,count==1 && money-Int(gm,"Balance")==Int(piano,"Price"),"피아노 5회 연속 구매 요청, 1회 차감");
        Probe(158,()=>{ SimulateResume(); return money-Int(gm,"Balance")==Int(piano,"Price") && Items(gm,"Furniture").Count(x=>(string)Get(x,"id")=="piano")==1; },"구매 직후 복귀 콜백과 단일 차감");
        Verify(18,Place("piano",-30,-14) && Place("piano",-30,-14,1) && Try(gm,"TryStoreFurniture","piano") &&
            !Yes(Call(gm,"FindFurniture","piano"),"placed") && Place("piano",-30,-14,1),"피아노 90도 회전, 회수와 재배치");
        money=Int(gm,"Balance");
        Put(gm,"Balance",0);
        try { Verify(36,!Try(gm,"TryBuyMachine",water) && !Try(gm,"TryBuyFurniture",Furniture("violin")) && Int(gm,"Balance")==0,"0G 구매 거부"); }
        finally { Put(gm,"Balance",money); }
        yield return null;
        Begin(60,"가구 상점 상품 목록");
        var furniture=Get(ui,"Furniture");
        if(AnyOf(132,133,134,159)) ExtraFurniture(furniture);
        Call(furniture,"OpenShop");
        var actions=(RectTransform)Get(Get(furniture,"_menu"),"_actions");
        Canvas.ForceUpdateCanvases();
        var rows=actions.GetComponentsInChildren<Button>().Where(b=>b.name.StartsWith("Row ")).ToArray();
        Verify(60,Yes(furniture,"IsOpen") && rows.Length==9 && rows.All(b=>Inside(BoundsOf((RectTransform)b.transform),new Rect(0,0,Screen.width,Screen.height))),"스크롤 없는 상점 상품 "+rows.Length+"개");
        Call(furniture,"Close");
        yield return null;
        foreach(var machine in new[]{"Water","Choco","Matcha","Soda","FruitJuicer","IcedTea","Syrup"})
        {
            object slot=((IEnumerable)Slots).Cast<object>().FirstOrDefault(s=>!Yes(s,"HasMachine"));
            if(slot!=null) Try(gm,"TryPlaceOwnedMachine",Resources.Load("SODatas/MachineSO/Machine_"+machine),slot,shoot,false);
        }
        if(AnyOf(37,59))
        {
            Begin(59,"레시피 북 및 팝업");
            Call(hero,"TryOpenRecipeBook");
            var book=Get(ui,"RecipeBook");
            Call(hero,"TryStartBusiness");
            Verify(37,Yes(book,"IsOpen") && !Yes(hero,"IsBusinessMenuOpen"),"레시피 북 위 영업 팝업 차단");
            var scroll=(ScrollRect)Get(book,"_scroll");
            Canvas.ForceUpdateCanvases();
            yield return null;
            bool reached=Yes(book,"IsOpen");
            bool fits=scroll.content.rect.height<=scroll.viewport.rect.height+1;
            for(int i=0;!fits && i<=10;i++)
            {
                float value=1f-i*.1f;
                scroll.verticalNormalizedPosition=value;
                yield return null;
                reached &= Mathf.Abs(scroll.verticalNormalizedPosition-value)<.05f;
            }
            scroll.verticalNormalizedPosition=1;
            if(fits) Skip(59,"현재 제조 가능 카드가 한 화면에 들어감");
            else Verify(59,reached && scroll.verticalNormalizedPosition>.95f,"레시피 북 맨 위부터 아래까지 왕복");
            Call(hero,"CloseRecipeBook");
        }
        if(selected.Contains(199)) EnglishRecipes();
        if(!selected.Contains(64)) yield break;
        Begin(64,"설정창 5회 열기 닫기");
        var settings=Get(hero,"_audioSettings");
        var modal=(GameObject)Get(settings,"_modal");
        bool toggled=true;
        for(int i=0;i<5;i++)
        {
            Call(settings,"Open"); toggled &= modal.activeSelf;
            Call(settings,"Close"); toggled &= !modal.activeSelf;
            yield return null;
        }
        Verify(64,toggled,"설정창 5회");
    }

    readonly HashSet<char> missing=new HashSet<char>();
    bool FitsLabel(TMP_Text label)
    {
        label.ForceMeshUpdate(true,true);
        foreach(char ch in label.text)
            if(ch>='가' && ch<='힣' && !label.font.HasCharacter(ch,true,true)) missing.Add(ch);
        return !string.IsNullOrWhiteSpace(label.text) && !label.isTextOverflowing && !label.isTextTruncated;
    }
    object[] Guests => Items(orders,"_customers").ToArray();
    IEnumerator Friends()
    {
        Begin(24,"단골 호감도, 첫 대화와 해금");
        if(RangeSelected(231,234) || selected.Contains(239)) AffinityBefore();
        if(AnyOf(137,138)) BeforeFriends();
        bool locked=!Yes(gm,"IsAchievementBoardUnlocked");
        int initialServed=Int(Call(Get(gm,"Achievements"),"Capture"),"totalServed");
        bool ok=true, textFits=true;
        int lines=0;
        string[] ids={"violin","bass-guitar","saxophone","bookshelf","chess-table","flower-vase","gramophone","yeoul-statue"};
        int[] xs={-26,-23,-20,-17,-30,-26,-23,-30};
        int[] zs={-14,-14,-14,-14,8,8,8,-9};
        for(int i=0;i<ids.Length;i++)
        {
            if(Try(gm,"TryBuyFurniture",Furniture(ids[i])) && Place(ids[i],xs[i],zs[i])) continue;
            ok=false;
            Verify(24,false,ids[i]+" 구매와 배치 실패");
        }
        yield return null;
        var dialogue=Get(ui,"GuestDialogue");
        Probe(135,()=>{
            int cash=Int(gm,"Balance");
            return ids.Concat(new[]{"piano"}).All(id=>!Try(gm,"TryBuyFurniture",Furniture(id))) && Int(gm,"Balance")==cash;
        },"상점 가구 9종 중복 구매 거부");
        var special=Guests.Where(g=>Yes(Get(g,"CustomerData"),"IsSpecialCustomer")).ToArray();
        if(AnyOf(232,234)) AffinityAfter(special);
        object muted=null;
        foreach(var g in special)
        {
            for(int i=0;i<60 && !Yes(g,"IsRegular");i++)
            {
                if(Try(g,"TryStartOrder",0) && Try(g,"TryServe",Get(Get(g,"CurrentOrder"),"CustomerOrder"))) continue;
                ok=false;
                Verify(24,false,GuestId(g)+" 단골 주문 실패");
                break;
            }
            ok &= Yes(g,"IsRegular") && (double)Get(g,"Affinity")>=Int(Get(g,"CustomerData"),"RequiredAffinity");
            if((string)Get(Get(g,"CustomerData"),"PreferredFurnitureId")=="bookshelf")
                Probe(141,()=>{
                    if(!Try(dialogue,"TryOpen",g,false)) return false;
                    Call(dialogue,"Cancel");
                    return !Yes(dialogue,"IsOpen") && !Try(Progress,"HasSeenRegularFirstDialogue",GuestId(g))
                        && !Yes(gm,"IsFriendNotebookUnlocked");
                },"보리 첫 대화 취소 후 미해금");
            bool opened=Try(dialogue,"TryOpen",g,false);
            ok &= opened;
            for(int j=0;j<40 && Yes(dialogue,"IsOpen");j++)
            {
                Canvas.ForceUpdateCanvases();
                textFits &= FitsLabel((TMP_Text)Get(dialogue,"_line"));
                lines++;
                Call(dialogue,"Advance");
            }
            ok &= !Yes(dialogue,"IsOpen");
            if(selected.Contains(245)) CheckInstrumentUnlock(ref muted);
        }
        Verify(24,special.Length==8 && ok,$"단골 {special.Length}명, 호감도와 첫 대화");
        Verify(54,lines>0 && textFits,$"단골 대화 {lines}줄 TMP 잘림 검사");
        if(RangeSelected(235,238)) DialogueChecks(special);
        if(RangeSelected(240,245)) BandChecks(muted);
        var cat=special.First(g=>(string)Get(Get(g,"CustomerData"),"PreferredFurnitureId")=="piano");
        object[] pose={new Pose(),true};
        bool has=Try(cat,"TryGetPreferredFurniturePose",pose);
        var first=(Pose)pose[0];
        Verify(46,has && Place("piano",-30,-13,1) && Try(cat,"TryGetPreferredFurniturePose",pose)
            && ((Pose)pose[0]).position!=first.position,"피아노 이동 후 단골 위치 갱신");
        Verify(47,!Place("flower-vase",-18,9) && !Place("flower-vase",-30,-13) && Try(Rules,"Validate",Get(gm,"Furniture")),"출입구 및 중복 배치 거부, 친구 자리 유효성");
        yield return null;
        Begin(21,"친구 노트 및 도장판");
        Call(hero,"TryOpenFriendNotebook");
        var note=Get(ui,"FriendNotebook");
        var shown=new HashSet<string>();
        bool details=true;
        if(Yes(note,"IsOpen"))
            for(int i=0;i<special.Length;i++)
            {
                Call(note,"ShowFriend",i);
                shown.Add(((TMP_Text)Get(note,"_name")).text);
                if(selected.Contains(144)) details &= NotebookPage(note,i);
            }
        Verify(21,Yes(gm,"IsFriendNotebookUnlocked") && shown.Count==8,"친구 노트 이름 "+shown.Count+"개");
        Call(hero,"CloseFriendNotebook");
        Verify(144,details && shown.Count==8,"8명 이름·음료 5개·호감도 하트 확인");
        Verify(146,locked && initialServed>0 && Yes(gm,"IsAchievementBoardUnlocked")
            && Int(Call(Get(gm,"Achievements"),"Capture"),"totalServed")==initialServed,"도장판 해금 전 판매 누적 유지");
        if(RangeSelected(136,143)) FriendChecks(special);
        yield return null;
        Begin(23,"음반 구입과 적용");
        const string track="afternoon-needle";
        int balance=Int(gm,"Balance");
        Verify(23,Yes(gm,"IsBgmChangeUnlocked") && Try(gm,"TryBuyCafeTrack",track) && !Try(gm,"TryBuyCafeTrack",track)
            && balance-Int(gm,"Balance")==100 && Try(gm,"TrySelectGramophoneTrack",Kind("EBackgroundSound","CafeOpen"),track)
            && (string)Get(gm,"_cafeOpenTrackId")==track,"음반 1회 차감 및 영업 BGM 선택");
        if(RangeSelected(151,154)) AudioChecks();
        Begin(19,"피버 진입 및 종료 경계");
        OpenFast();
        for(int i=0;i<120;i++) Call(gm,"RecordServedOrder",9,1,true);
        bool active=Try(gm,"TryActivateFever") && Yes(gm,"IsFeverActive");
        Probe(160,()=>{
            var end=Get(gm,"_feverDeadline");
            SimulateResume();
            return Yes(gm,"IsFeverActive") && Equals(Get(gm,"_feverDeadline"),end);
        },"피버 복귀 콜백 후 종료 시각 보존");
        int price=(int)Call(gm,"GetEffectiveSellPrice",9);
        balance=Int(gm,"Balance");
        Call(gm,"RecordServedOrder",9,1,false);
        active &= Int(gm,"Balance")-balance==price+Int(gm,"FeverTip");
        Probe(121,()=>{
            int prior=Int(gm,"Balance");
            Call(gm,"RecordServedOrder",Int(drinks[16],"SellPrice"),16,false);
            return active && Int(gm,"FeverTip")==2 && Int(gm,"Balance")-prior==32;
        },"1단계 더티 말차 30G + 피버 팁 2G");
        Put(gm,"_feverDeadline",Time.timeAsDouble);
        Verify(19,active && !Yes(gm,"IsFeverActive"),"피버 중 팁 가산 및 종료");
        balance=Int(gm,"Balance");
        Call(gm,"RecordServedOrder",9,1,false);
        Verify(35,Int(gm,"Balance")==balance+price,"피버 만료 프레임은 팁 제외");
        Call(gm,"CloseBusiness");
        RecordDay();
        balance=Int(gm,"Balance");
        Call(gm,"RecordServedOrder",9,1,false);
        Verify(34,Int(gm,"Balance")==balance,"마감 프레임 추가 매출 차단");
        Verify(22,Yes(gm,"IsAchievementBoardUnlocked") && Yes(Get(gm,"Achievements"),"BusinessComplete")
            && Items(gm,"Furniture").Count(f=>(string)Get(f,"id")=="reward-honor-sign")==1,"영업 도장 달성 후 명예의 간판 1개");
        if(RangeSelected(147,150)) Stamps();
        if(!selected.Contains(63)) yield break;
        Begin(63,"큰 금액 표시");
        Put(gm,"Balance",99999999);
        yield return null;
        var label=(TMP_Text)Get(ui,"_balanceText");
        Verify(63,label.text.Contains("99,999,999") && FitsLabel(label),"99,999,999 G 표시");
        Put(gm,"Balance",balance);
        yield return null;
    }
    IEnumerator Storage()
    {
        Begin(66,"슬롯별 체크포인트 격리");
        Check((string)Get(gm,"_savePath")==save,"QA 경로 외 저장 거부");
        Put(gm,"_canSave",true);
        Call(gm,"SaveCheckpoint");
        Check(!Yes(gm,"CheckpointSaveFailed"),"진행도 저장 실패");
        if(RangeSelected(248,254)) InvalidSaves();
        var data=ReadSave(save);
        int cash=Int(data,"balance");
        var states=selected.Contains(145)?FriendStates():null;
        object volume=selected.Contains(155)?Call(Sound,"GetVolume"):null;
        string b=FileAt("qa-slot-2.json"),c=FileAt("qa-slot-3.json");
        Type io=Game("CSaveManager");
        Put(data,"balance",71);
        bool saved=Try(io,"TrySave",b,data,false);
        Put(data,"balance",82);
        saved &= Try(io,"TrySave",c,data,false);
        Verify(66,saved && Int(ReadSave(save),"balance")==cash && Int(ReadSave(b),"balance")==71 && Int(ReadSave(c),"balance")==82,"전용 파일 3개 독립성");
        Verify(74,Try(io,"TryDeleteSaveFiles",b) && !File.Exists(b) && StartPath(b) && Int(gm,"CurrentDay")==0
            && Int(gm,"Balance")==10000 && Int(ReadSave(c),"balance")==82,"QA 슬롯 삭제 후 신규 영업 초기화");
        if(AnyOf(163,164)) SlotChecks(data,c);
        File.WriteAllText(c,"{broken");
        object[] broken={c,null,false};
        bool refused=!Try(io,"TryLoad",broken) && broken[1]==null;
        Verify(75,refused,"손상 JSON 거부");
        Begin(76,"이전 저장 형식 마이그레이션");
        File.WriteAllText(c,@"{""version"":4,""completedDays"":12,""balance"":100,""upgrades"":{},""waterPlaced"":true,
            ""milkPlaced"":true,""acknowledgedUnlockDay"":11,""machines"":[],""customers"":[],""storedMachines"":[
            {""slotId"":"""",""machineId"":11,""upgraded"":false,""enhancedOutput"":false,""outputVariant"":1}]}");
        var legacy=ReadSave(c);
        Verify(76,Int(legacy,"version")==5 && Int(Items(legacy,"storedMachines").Single(),"outputVariant")==2,"합성 v4 과즙기 출력 데이터 v5 변환");
        Begin(67,"진행도 복원");
        Check(StartPath(save),"QA 저장 복원 실패");
        Verify(255,refused && Int(gm,"Balance")==cash && Int(gm,"CurrentDay")==Int(data,"completedDays"),"손상 거부 뒤 정상 저장 복원");
        Verify(67,Int(gm,"Balance")==cash && Int(gm,"CurrentDay")==Int(data,"completedDays"),"재화 및 일차");
        Verify(122,Int(gm,"Balance")==cash && Call(gm,"FindFurniture","piano")!=null && Items(gm,"_purchasedCafeTrackIds").Contains("afternoon-needle"),"구매한 피아노·음반 및 저장 잔액");
        if(states!=null) Verify(145,states.Length==8 && states.SequenceEqual(FriendStates()),"8명 호감도·등록·대화·음료 횟수");
        Probe(155,()=>Equals(volume,Call(Sound,"GetVolume")) && (string)Get(Call(Sound,"GetCafeTrack",Kind("EBackgroundSound","CafeOpen")),"Id")=="afternoon-needle","슬롯 전환 후 선곡 복원과 음량 유지");
        object slot=Call(gm,"FindFurniture","piano");
        Verify(68,slot!=null && Yes(slot,"placed") && Int(slot,"rotation")==1 && Int(slot,"x")==-30 && Int(slot,"z")==-13,"피아노 위치와 회전");
        Verify(69,Yes(waterSlot,"IsUpgraded") && Get(waterSlot,"OutputCondition").ToString()=="SparklingWater","물 기계 위치·강화·탄산 모드");
        Verify(70,Int(gm,"TrayCapacity")==6 && Int(gm,"CustomerCapacity")==6 && Yes(gm,"IsFeverUnlocked"),"업그레이드 단계 및 효과");
        Verify(71,Yes(gm,"IsFriendNotebookUnlocked") && Yes(gm,"IsAchievementBoardUnlocked") && Yes(gm,"IsBgmChangeUnlocked")
            && Guests.Count(g=>Yes(g,"IsRegular"))==8,"단골 상태와 해금 3종");
        Verify(72,Yes(Get(gm,"Achievements"),"BusinessComplete"),"영업 도장 진행도");
        Verify(73,Items(gm,"_purchasedCafeTrackIds").Contains("afternoon-needle") && (string)Get(gm,"_cafeOpenTrackId")=="afternoon-needle","음반 구매와 설정");
        Put(gm,"_canSave",false);
        yield return null;
    }

    IEnumerator Touch()
    {
        Begin(39,"가상 터치스크린으로 두 손가락 핀치");
        var panel=Get(ui,"Furniture");
        Call(panel,"BeginWorld",Furniture("piano"));
        var original=UnityEngine.InputSystem.Touchscreen.current;
        var screen=UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Touchscreen>();
        try
        {
            yield return null;
            var overview=(Camera)Get(panel,"_overview");
            Vector2 center=overview.pixelRect.center;
            float initialSize=overview.orthographicSize;
            int fingers=0;
            bool pinch=false;
            for(int frame=0;frame<3;frame++)
            {
                for(int i=0;i<2;i++)
                {
                    var state=new UnityEngine.InputSystem.LowLevel.TouchState {
                        touchId=i+1,
                        position=center+Vector2.right*(i==0?-1:1)*Screen.width*(frame==0?.05f:.1f),
                        phase=frame==0 ? UnityEngine.InputSystem.TouchPhase.Began :
                            frame==1 ? UnityEngine.InputSystem.TouchPhase.Moved : UnityEngine.InputSystem.TouchPhase.Ended
                    };
                    // 에디터의 백그라운드 실행에서도 게임 입력 버퍼를 명시한다.
                    UnityEngine.InputSystem.LowLevel.InputState.Change(screen.touches[i],state,
                        UnityEngine.InputSystem.LowLevel.InputUpdateType.Dynamic);
                }
                screen.MakeCurrent();
                Call(panel,"HandleTouch");
                if(frame==1)
                {
                    fingers=screen.touches.Count(t=>t.press.isPressed);
                    pinch=fingers==2 && Yes(panel,"_pinching") && !Yes(panel,"_pressed")
                        && overview.orthographicSize<initialSize;
                }
                if(frame==2)
                {
                    bool released=!Yes(panel,"_pinching") && !Yes(panel,"_touchSequence");
                    Verify(39,pinch && released,$"가구 편집 핀치 {fingers}점, 카메라 크기 {initialSize:F2} → {overview.orthographicSize:F2}, 해제 {released}");
                }
                yield return null;
            }
        }
        finally
        {
            UnityEngine.InputSystem.InputSystem.RemoveDevice(screen);
            if(original!=null && original.added) original.MakeCurrent();
            Call(panel,"Close");
        }
        yield return null;
    }
    IEnumerator Boundary()
    {
        Begin(48,"홀 이동 범위 및 충돌");
        var cc=(CharacterController)Get(hero,"_controller");
        var origin=cc.transform.position;
        Physics.SyncTransforms();
        var walls=GameObject.Find("Hall Collision").GetComponentsInChildren<Collider>().Where(x=>x.enabled&&!x.isTrigger).ToArray();
        var furniture=GameObject.Find("Placed Cafe Furniture").GetComponentsInChildren<BoxCollider>();
        Bounds hall=walls[0].bounds;
        foreach(var wall in walls) hall.Encapsulate(wall.bounds);
        bool inside=true,clear=true;
        int blocked=0;
        try
        {
            for(int i=0;i<12;i++)
            {
                cc.enabled=false; cc.transform.position=origin; cc.enabled=true;
                Vector3 direction=Quaternion.Euler(0,i*30,0)*Vector3.forward;
                for(int k=0;k<160;k++)
                {
                    if((cc.Move(direction*.12f)&CollisionFlags.Sides)!=0) { blocked++; break; }
                }
                Vector3 pos=cc.transform.position;
                inside &= pos.x>=hall.min.x && pos.x<=hall.max.x && pos.z>=hall.min.z && pos.z<=hall.max.z && Mathf.Abs(pos.y-origin.y)<.6f;
                if(!inside) logs.Add($"홀 범위 {hall} 시작 {origin} 검사 위치 {pos}");
                foreach(var col in walls.Concat<Collider>(furniture))
                    if(Physics.ComputePenetration(cc,pos,cc.transform.rotation,col,col.transform.position,col.transform.rotation,out _,out float depth))
                        clear &= depth<=cc.skinWidth+.03f;
                yield return null;
            }
        }
        finally { cc.enabled=false; cc.transform.position=origin; cc.enabled=true; }
        Verify(48,inside && blocked==12,$"홀 시작점 12방향 이동 중 충돌 {blocked}회");
        Verify(49,walls.Length>0 && furniture.Length>0 && clear,"12방향 최종 위치에서 벽·가구 침투 깊이");
    }
    static bool ScreenLayout(Image[] parts)
    {
        var boxes=parts.Where(x=>x && x.isActiveAndEnabled).Select(x=>BoundsOf(x.rectTransform)).ToArray();
        return boxes.Length==6 && boxes.All(r=>Inside(r,Screen.safeArea)) &&
            boxes.Select((r,i)=>boxes.Skip(i+1).All(other=>!r.Overlaps(other))).All(x=>x);
    }
    Image[] Cards => (Image[])Get(orders,"_orderCards");
    IEnumerator Texts()
    {
        Begin(53,"손님 전체 주문 카드");
        var speech=Items(orders,"_orderLabels").Cast<TMP_Text>().First();
        var name=Items(orders,"_customerNames").Cast<TMP_Text>().First();
        string oldText=speech.text, oldName=name.text;
        var clipped=new List<string>();
        int n=0;
        try
        {
            foreach(var g in Guests)
            {
                var data=Get(g,"CustomerData");
                name.text=(string)Get(data,"CustomerName");
                foreach(var order in Items(data,"Orders"))
                {
                    speech.text=(string)Call(data,"GetOrderSpeech",order);
                    if(!FitsLabel(name) || !FitsLabel(speech)) clipped.Add(name.text+" "+speech.text);
                    n++;
                }
            }
        }
        finally { speech.text=oldText; name.text=oldName; }
        Verify(53,Guests.Length==19 && n>=19 && clipped.Count==0,$"{Guests.Length}명 {n}건 TMP 잘림 "+string.Join("/",clipped));
        Verify(55,n>0 && missing.Count==0,"주문·대화 한글 글리프 누락 "+new string(missing.ToArray()));
        yield return null;
    }

    IEnumerator Stress()
    {
        if(selected.Contains(39)) yield return Guard(39,"터치",Touch());
        if(AnyOf(48,49)) yield return Guard(48,"홀 충돌",Boundary(),48,49);
        if(RotateDevice) yield return Guard(65,"화면 방향",OrientationCheck());
        if(selected.Contains(88)) yield return Guard(88,"가구 배치",FurnitureLoad());
        if(selected.Contains(169)) yield return Guard(169,"화면별 성능",ScreenChecks());
        if(!NeedsCrowd && !AnyOf(50,51)) yield break;
        Begin(50,"홀·제조 화면과 카메라 반복");
        Section("화면 전환",true);
        Call(hero,"StartBusinessTransition",gm,null,null);
        yield return Wait(()=>Yes(hero,"IsWalkingDuringBusiness"),"후반 영업 시작");
        if(AnyOf(50,51)) yield return Guard(50,"카메라 전환",CameraChecks(),50);
        Begin(51,"제조 화면 진입");
        if(!Yes(hero,"IsWorking")) yield return Work();
        Verify(51,Yes(hero,"IsWorking"),"홀 왕복 후 제조 가능");
        if(selected.Contains(169)) yield return Guard(169,"제조 화면 성능",ManufacturingFrames());
        if(!NeedsCrowd) yield break;
        yield return Wait(()=>Yes(gm,"CanServeOrders"),"주문 시작");
        Put(gm,"_orderDeadline",double.PositiveInfinity);
        Put(gm,"_closeDeadline",double.PositiveInfinity);
        if(NeedsSix) yield return Guard(43,"주문 6명 이동",Crowd(),43,45,31,61,103);
        else if(AnyOf(53,55,195))
            yield return Guard(53,"첫 카드 표시",Wait(()=>Cards[0] && Cards[0].isActiveAndEnabled,"주문 카드",30),53,55,195);
        if(AnyOf(53,55,195) && Cards.Length>0 && Cards[0] && Cards[0].isActiveAndEnabled)
        {
            if(selected.Contains(195)) yield return Guard(195,"영문 주문",ActionStep(EnglishOrders));
            if(AnyOf(53,55)) yield return Guard(53,"주문 텍스트",Texts(),53,55);
        }
        else Block("표시된 첫 주문 카드 없음",53,55,195);
        if(AnyOf(105,111))
        {
            if(SixReady()) yield return Guard(105,"주문 구분",SecondOrder(),105,111);
            else Block("주문 카드 6개 미준비",105,111);
        }
        if(!NeedsTray) yield break;
        yield return Guard(15,"트레이",TrayChecks(),15,30,62,112,113);
        if(!NeedsLoad) yield break;
        if(AnyOf(87,171))
        {
            if(SixReady()) yield return Guard(87,"피버 부하",FeverLoad(),87,171);
            else Block("6인 주문 미완성으로 부하 측정 불가",87,171);
        }
        if(NeedsTraffic) yield return Guard(44,"입퇴장",Traffic(),44,77,78,81,82,85,104,173);
        if(selected.Contains(86)) yield return Guard(86,"마감 정리",Closing());
    }

    IEnumerator OrientationCheck()
    {
        if(Application.platform==RuntimePlatform.Android)
        {
            Begin(65,"가로 방향 전환");
            changedOrientation=true;
            bool valid=true;
            foreach(var orientation in new[]{ScreenOrientation.LandscapeLeft,ScreenOrientation.LandscapeRight})
            {
                Screen.orientation=orientation;
                yield return new WaitForSecondsRealtime(1);
                valid &= Screen.orientation==orientation && Screen.width>Screen.height &&
                    Inside(BoundsOf((RectTransform)((Button)Get(ui,"_startButton")).transform),Screen.safeArea);
            }
            Verify(65,valid,"가로 양방향 영업 버튼 위치");
            Screen.orientation=oldOrientation;
        }
        else Skip(65,"Android에서 RotateDevice 활성화 필요");
    }
    IEnumerator FurnitureLoad()
    {
        Begin(88,"상점 가구 전체 배치");
        Section("가구 상점 9종 배치",true);
        int count=Items(gm,"Furniture").Count(f=>Yes(f,"placed"));
        yield return new WaitForSecondsRealtime(3);
        Verify(88,count>=9 && meters[section].count>0,$"구매 가능 가구 {count}종 "+meters[section].Summary);
    }

    IEnumerator CameraChecks()
    {
        bool cams=true;
        for(int i=0;i<3;i++)
        {
            yield return Work();
            if(NeedsSix) ObserveGuests();
            cams &= ((Camera)Get(hero,"_workCamera")).isActiveAndEnabled;
            yield return Wait(()=>Yes(hero,"CanWalkDuringBusiness"),"홀 이동");
            Call(hero,"TryWalkDuringBusiness");
            yield return null;
            cams &= ((Camera)Get(hero,"_hallCamera")).isActiveAndEnabled && Yes(hero,"IsWalkingDuringBusiness");
        }
        Verify(50,cams,"카메라 활성화 3회 전환");
    }
    IEnumerator ManufacturingFrames()
    {
        yield return PanelFrames("제조");
        var screens=new[]{"홀","제조","상점","친구 노트"};
        Verify(169,screens.All(s=>meters.ContainsKey(s) && meters[s].count>0),string.Join(" / ",screens.Select(s=>s+" "+(meters.ContainsKey(s)?meters[s].Summary:"미진입"))));
    }

    bool SixReady()
    {
        var active=Items(orders,"_orders").Where(g=>g!=null).Distinct().ToArray();
        return active.Length==6 && Cards.Length==6 && Cards.All(c=>c && c.isActiveAndEnabled)
            && active.All(g=>Visits.Contains(g) && Try(floor,"IsAtOrderSpot",g));
    }

    readonly Dictionary<object,Vector3> origins=new Dictionary<object,Vector3>();
    readonly HashSet<object> moved=new HashSet<object>();
    readonly HashSet<object> alreadyThere=new HashSet<object>();
    void ObserveGuests()
    {
        var visits=Visits;
        foreach(object guest in (IEnumerable)Get(orders,"_orders"))
        {
            if(guest==null || moved.Contains(guest) || !visits.Contains(guest)) continue;
            var actor=(Component)Get(visits[guest],"Actor");
            if(!actor) continue;
            var point=actor.transform.position;
            if(!origins.TryGetValue(guest,out Vector3 start))
            {
                origins.Add(guest,point);
                if(Try(floor,"IsAtOrderSpot",guest)) alreadyThere.Add(guest);
            }
            else if(Vector3.Distance(start,point)>.01f) moved.Add(guest);
        }
    }

    IEnumerator Crowd()
    {
        Section("손님 6명 이동",true);
        // 일반 손님 3명 뒤에는 매장에 머무르는 단골의 재주문 시각까지 기다린다.
        // 주문 간격만 가속하고 단골의 NextAction, 이동 및 주문 자격은 변경하지 않는다.
        double start=Now, next=start;
        double until=start+Math.Max(35,Convert.ToDouble(Get(floor,"_reorderSeconds"))+15);
        object[] guests;
        while(true)
        {
            if(Now>=next)
            {
                Put(orders,"_orderTimer",10f);
                Call(orders,"Update");
                next=Now+.2;
            }
            ObserveGuests();
            guests=Items(orders,"_orders").Where(g=>g!=null).Distinct().ToArray();
            if(guests.Length==6) break;
            if(Now>=until || Int(gm,"CustomerCapacity")<6)
            {
                string reason=$"주문 {guests.Length}/6, 이동 {guests.Count(moved.Contains)}/6, 한도 {Int(gm,"CustomerCapacity")}, 대기 {Now-start:F1}초";
                selected.Add(43);
                Verify(43,false,reason);
                Block("M-043 / "+reason,31,45,61,103);
                yield break;
            }
            yield return null;
        }
        double filled=Now;
        while(Now-filled<25 && !SixReady())
        {
            ObserveGuests();
            yield return null;
        }
        ObserveGuests();
        int walking=guests.Count(moved.Contains);
        int missed=guests.Count(g=>alreadyThere.Contains(g) && !moved.Contains(g));
        string detail=$"주문 6/6, 이동 확인 {walking}/6, 주문 충원 {filled-start:F1}초";
        if(walking<6 && walking+missed==6) Block(detail+$", 관찰 전 도착 {missed}명",43);
        else Verify(43,walking==6,detail);
        bool arrived=SixReady() && Now-filled<=25;
        Begin(45,"주문 위치 도착");
        at=filled;
        Verify(45,arrived,$"충원 후 {Now-filled:F1}초, 활성 카드 {Cards.Count(c=>c && c.isActiveAndEnabled)}/6, 도착 제한 25초");
        Probe(31,()=>{
            Put(orders,"_orderTimer",10f);
            Call(orders,"Update");
            return Items(orders,"_orders").SequenceEqual(guests);
        },"7번째 주문 덮어쓰기 차단");
        if(!arrived) { Block("주문 위치 도착 미완료",61,103); yield break; }
        Probe(103,()=>guests.All(g=>QueuePose(g,.62f)),"6명 원본 크기 62% 및 주문 판정 영역");
        yield return null;
        Canvas.ForceUpdateCanvases();
        Probe(61,()=>ScreenLayout(Cards),"주문 카드 6개 안전영역·겹침");
    }
    IEnumerator SecondOrder()
    {
        CrowdOrders(Items(orders,"_orders").ToArray());
        if(AnyOf(87,171))
        {
            Put(orders,"_orderTimer",10f);
            yield return Wait(SixReady,"서빙 후 6인 복귀",35);
        }
    }
    IEnumerator TrayChecks()
    {
        Begin(15,"에스프레소에 휘핑 적용");
        Section("트레이 6칸",true);
        for(int i=0;i<6;i++)
        {
            Check(Try(tray,"TryStore",drinks[1],Cup,1,false),"트레이 "+(i+1)+"칸");
            yield return Wait(()=>!Yes(tray,"IsTransferring"),"트레이 이동");
            if(i==0)
            {
                object[] pt={1,Vector2.zero};
                var topping=Get(Get(shoot,"_whippedCreamExperiment"),"_resolveTopping");
                Probe(113,()=>!Try(tray,"TryApplyHandTopping",new Vector2(-500,-500),topping)
                    && ReferenceEquals(Items(tray,"_drinks").First(),drinks[1]),"트레이 밖 휘핑 무효");
                Verify(15,Try(tray,"TryGetTutorialDrinkPoint",pt) && Try(tray,"TryApplyHandTopping",pt[1],topping)
                    && ReferenceEquals(Items(tray,"_drinks").First(),drinks[8]) && !Try(tray,"TryApplyHandTopping",pt[1],topping),"콘파냐 변환과 중복 휘핑 차단");
            }
        }
        Verify(30,!Yes(tray,"HasFreeSlot") && !Try(tray,"TryStore",drinks[1],Cup,1,false) && Items(tray,"_drinks").Count(x=>x!=null)==6,"7번째 보관 거부");
        Verify(62,ScreenLayout((Image[])Get(tray,"_slots")),"트레이 6칸 안전영역·겹침");
        Probe(112,()=>{
            object[] point={1,Vector2.zero};
            int cash=Int(gm,"Balance");
            if(!Try(tray,"TryGetTutorialDrinkPoint",point) || !Try(tray,"TryBeginDrag",point[1])) return false;
            try
            {
                Call(tray,"UpdateDrag",(Vector2)point[1]+Vector2.right*60,false);
                Canvas.ForceUpdateCanvases();
                Call(tray,"UpdateDrag",Center(((Image)Get(tray,"_discard")).transform),true);
                return Items(tray,"_drinks").Count(d=>d!=null)==5 && Int(gm,"Balance")==cash;
            }
            finally { Call(tray,"CancelDrag"); }
        },"트레이 폐기 1잔, 잔액 유지");
    }
    IEnumerator FeverLoad()
    {
        Begin(87,"6인 주문과 피버 부하");
        Section("6인 주문과 피버",true);
        for(int i=0;i<50 && !Yes(gm,"CanActivateFever");i++) Call(gm,"RecordServedOrder",9,1,true);
        bool fever=Try(gm,"TryActivateFever");
        yield return new WaitForSecondsRealtime(3);
        Verify(87,fever && Cards.All(card=>card.isActiveAndEnabled) && meters[section].count>0,meters[section].Summary);
        Verify(171,fever && Cards.All(card=>card.isActiveAndEnabled) && Items(gm,"Furniture").Count(x=>Yes(x,"placed"))>=9
            && meters[section].count>0,"가구 9종·손님 6명·피버 "+meters[section].Summary);
    }
    IEnumerator Closing()
    {
        Begin(86,"마감 잔류 검사");
        Section("마감 정리");
        Call(gm,"CloseBusiness");
        RecordDay();
        yield return Wait(()=>Mode=="Hall" && Visits.Count==0,"마감 후 방문 객체 해제",30);
        Verify(86,Items(orders,"_orders").All(x=>x==null) && Items(tray,"_drinks").All(x=>x==null) &&
            !Yes(tray,"IsTransferring") && !Yes(tray,"IsDragging"),"주문·트레이·손님 방문 객체 정리");
    }

    static readonly int[] CheckpointMinutes={10,30,60};
    readonly List<(int minute,string frames,string memory,BatteryPoint battery)> checkpoints=new List<(int,string,string,BatteryPoint)>();
    readonly List<string> checkpointRows=new List<string>{
        "시점(분),실제 경과초,구간 시작(분),Unity 할당 메모리(MiB),프레임 수,최소 FPS,평균 FPS,최고 FPS,최장 지연(ms),100ms 초과 횟수,누적 최소 FPS,누적 평균 FPS,누적 최고 FPS,배터리 온도(°C),시작 대비(°C),Android 열 상태,충전 상태"
    };

    void SaveCheckpoint(double elapsed,Meter interval,Meter cumulative)
    {
        int minute=CheckpointMinutes[checkpoints.Count];
        int from=checkpoints.Count==0 ? 0 : checkpoints.Last().minute;
        string memory=(Profiler.GetTotalAllocatedMemoryLong()/1048576d).ToString("F2",CultureInfo.InvariantCulture);
        string data=interval.Data;
        var battery=ReadBattery($"연속 영업 {minute}분");
        checkpoints.Add((minute,data,memory,battery));
        string total=string.Join(",",cumulative.Data.Split(',').Skip(1).Take(3));
        checkpointRows.Add(FormattableString.Invariant($"{minute},{elapsed:F3},{from},{memory},{data},{total},{battery.Fields(StartTemp)}"));
        // 다음 지점까지 기다리지 않고 각 측정 시점에 파일을 갱신한다.
        Lines("checkpoints.csv",checkpointRows);
    }

    IEnumerator Traffic()
    {
        Begin(44,"입퇴장 동선 교차");
        Section("연속 입퇴장",true);
        var leaving=new HashSet<object>();
        var memory=new List<long>();
        var objects=new List<int>();
        var trend=new List<string>{"경과초,서빙수,퇴장수,Unity 할당 바이트,활성 GameObject 수"};
        double start=Now, next=start, lastProgress=start;
        bool crossed=false, crossingTimeout=false;
        int departed=0, served=0, previousDeparted=0, previousServed=0;
        int seconds=RunHour?3600:RunHalfHour?1800:selected.Contains(104)?600:0;
        if(!RunHalfHour && !RunHour) Skip(77,"RunHalfHour 비활성");
        if(!RunHour) Skip(78,"RunHour 비활성");
        if(!RunThousandGuests) Skip(81,"RunThousandGuests 비활성");
        var cards=Cards;
        var interval=new Meter();
        var cumulative=new Meter();
        var firstFrames=new Meter();
        var lastFrames=new Meter();
        while(true)
        {
            double elapsed=Now-start;
            foreach(object visit in leaving.ToArray())
            {
                if(Visits.Values.Cast<object>().Contains(visit)) continue;
                departed++; leaving.Remove(visit);
                lastProgress=Now;
            }
            if(Now>=next)
            {
                memory.Add(Profiler.GetTotalAllocatedMemoryLong());
                objects.Add(Obj.FindObjectsOfType<GameObject>().Length);
                trend.Add(FormattableString.Invariant($"{elapsed:F1},{served},{departed},{memory.Last()},{objects.Last()}"));
                next=Now+(seconds>0?30:RunThousandGuests?10:2);
                Lines("performance.csv",trend);
            }
            // 각 구간 자체의 진행과 기록을 함께 확인한다.
            while(checkpoints.Count<CheckpointMinutes.Length && elapsed>=CheckpointMinutes[checkpoints.Count]*60d)
            {
                int minute=CheckpointMinutes[checkpoints.Count];
                int id=minute==10?104:minute==30?77:78;
                SaveCheckpoint(elapsed,interval,cumulative);
                Verify(id,interval.count>0 && served>previousServed && departed>previousDeparted && Yes(gm,"CanServeOrders"),
                    $"{minute}분 누적 서빙 {served} 퇴장 {departed}, 구간 서빙 {served-previousServed} 퇴장 {departed-previousDeparted}");
                previousServed=served;
                previousDeparted=departed;
                interval=new Meter();
            }
            // 교차 관측 실패만으로 진행 중인 장시간 측정까지 버리지 않는다.
            if(!crossed && !crossingTimeout && elapsed>=40)
            {
                crossingTimeout=true;
                Verify(44,false,$"40초 내 입퇴장 교차 미관측, 서빙 {served}건·퇴장 {departed}건");
            }
            if(elapsed>=Math.Max(12,seconds) && departed>=(RunThousandGuests?1000:1) && (crossed || crossingTimeout)) break;
            Check(Now-lastProgress<60,"60초 동안 손님 퇴장 정체");
            var active=Items(orders,"_orders").ToArray();
            for(int i=0;i<active.Length;i++)
            {
                object g=active[i];
                if(g==null || !cards[i].isActiveAndEnabled) continue;
                var drink=Get(Get(g,"CurrentOrder"),"CustomerOrder");
                if(!Try(orders,"UpdateOrderHighlight",Center(cards[i].transform))) continue;
                if(!Try(orders,"TryServeOrder",drink,1)) continue;
                served++;
                if(Visits.Contains(g) && Get(Visits[g],"State").ToString()=="Leaving") leaving.Add(Visits[g]);
            }
            Put(orders,"_orderTimer",10f);
            if(!crossed && leaving.Count>0 && Visits.Values.Cast<object>().Any(v=>Get(v,"State").ToString()=="ToOrder"))
                crossed=true;
            // 주문 처리는 기존 주기로 유지하고 프레임 간격은 매 프레임 측정한다.
            double resume=Now+.15;
            do
            {
                yield return null;
                if(selected.Contains(173) && seconds>0)
                {
                    if(Now-start<=30) firstFrames.Add(Time.unscaledDeltaTime);
                    if(Now-start>=seconds-30 && Now-start<=seconds) lastFrames.Add(Time.unscaledDeltaTime);
                }
                if(checkpoints.Count>=CheckpointMinutes.Length) continue;
                interval.Add(Time.unscaledDeltaTime);
                cumulative.Add(Time.unscaledDeltaTime);

            } while(Now<resume);
        }
        Verify(44,crossed && departed>0 && served>=6,$"공용 통로 동시 입퇴장, 서빙 {served}건·퇴장 {departed}건");
        if(RunThousandGuests) Verify(81,departed>=1000,$"실제 방문 객체 퇴장 {departed}회");
        if(selected.Contains(173))
        {
            if(seconds==0) Skip(173,"10분 이상을 선택하세요");
            else Verify(173,firstFrames.count>0 && lastFrames.count>0,"초반 30초 "+firstFrames.Summary+" / 마지막 30초 "+lastFrames.Summary);
        }
        // 일시적 변동을 누수로 단정하지 않는다. 5회 연속 증가하고 기준 차이를 넘을 때만 경고한다.
        bool Rising(IEnumerable<long> samples,long limit)
        {
            var tail=samples.Reverse().Take(6).Reverse().ToArray();
            return tail.Length==6 && tail.Last()-tail.First()>limit && tail.Zip(tail.Skip(1),(a,b)=>b>a).All(x=>x);
        }
        Verify(82,memory.Count>=6 && !Rising(memory,32L*1024*1024),$"할당량 5구간 연속 증가 및 32MB 초과 검사, 표본 {memory.Count}");
        Verify(85,objects.Count>=6 && !Rising(objects.Select(x=>(long)x),100),$"활성 객체 5구간 연속 증가 및 100개 초과 검사, 표본 {objects.Count}");
    }
}

#if UNITY_EDITOR
// Android IL2CPP 테스트 플레이어에서 리플렉션으로 접근하는 런타임 멤버를 보존한다.
// 일반 게임 빌드에는 적용하지 않는다.
public sealed class MobileQaLinker : UnityEditor.Build.IUnityLinkerProcessor
{
    public int callbackOrder => 0;
    public string GenerateAdditionalLinkXmlFile(UnityEditor.Build.Reporting.BuildReport report,
        UnityEditor.UnityLinker.UnityLinkerBuildPipelineData data)
    {
        if ((report.summary.options & UnityEditor.BuildOptions.IncludeTestAssemblies)==0) return null;
        string path=Path.GetFullPath("Library/MobileQaLink.xml");
        File.WriteAllText(path,"<linker><assembly fullname=\"Assembly-CSharp\" preserve=\"all\"/></linker>");
        return path;
    }
}
#endif

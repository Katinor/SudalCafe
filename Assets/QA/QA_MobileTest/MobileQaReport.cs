using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;

// 게임 씬과 분리된 오프라인 결과표. 같은 파일을 휴대폰과 공유 ZIP에서 사용한다.
public partial class MobileAutoTest
{
    static string Html(string text) => System.Net.WebUtility.HtmlEncode(text ?? "");

    void SavePhoneReport(int[] ids,double seconds)
    {
        var names=typeof(MobileAutoTest).GetMethods(BindingFlags.Instance|BindingFlags.Public)
            .Where(m=>m.Name.StartsWith("M_",StringComparison.Ordinal) && m.Name.Length>6)
            .ToDictionary(m=>int.Parse(m.Name.Substring(2,3)),m=>m.Name.Substring(6).Replace('_',' '));
        int Count(Outcome status) => ids.Count(i=>GetResult(i).Status==status);
        var page=new StringBuilder(ReportHeader);
        var duration=TimeSpan.FromSeconds(seconds);
        bool interrupted=!planFinished;
        page.Append("<header><strong>").Append(interrupted?"자동화 테스트 중단":"자동화 테스트 완료").Append("</strong><small>")
            .Append(Html(SystemInfo.deviceModel)).Append(" · v").Append(Html(Application.version))
            .Append(" · ").Append(duration.ToString(@"hh\:mm\:ss")).Append("</small></header>");
        string run=Path.GetFileName(folder);
        page.Append("<nav>");
        void Tab(string id,string label) => page.Append("<label for='").Append(id).Append("'>").Append(label).Append("</label>");
        Tab("home","요약"); Tab("all","전체 "+ids.Length); Tab("passed","통과 "+Count(Outcome.Pass)); Tab("failed","실패 "+Count(Outcome.Fail));
        Tab("skipped","건너뜀 "+Count(Outcome.Skip)); Tab("fps","구간별 성능");
        page.Append("</nav><main><section class='home'><div class='totals'>");
        void Total(Outcome status,string tab,string korean) =>
            page.Append($"<label class='{status}' for='{tab}'>{korean}<b>{Count(status)}</b></label>");
        Total(Outcome.Pass,"passed","통과"); Total(Outcome.Fail,"failed","실패"); Total(Outcome.Skip,"skipped","건너뜀");
        page.Append("</div><div class='play'><h2>일반속도 플레이</h2>");
        if(play.count>0)
        {
            var fields=play.Data.Split(',');
            page.Append("<div class='metrics'>");
            void Metric(string title,int index) => page.Append($"<div>{title}<b>{(fields[index]==""?"—":fields[index])}</b></div>");
            Metric("최소 FPS",1); Metric("평균 FPS",2); Metric("최고 FPS (1초)",3); Metric("최장 지연 (ms)",4);
            page.Append("</div>");
        }
        else page.Append("<p>측정된 일반속도 플레이 구간이 없어요.</p>");
        page.Append("</div><footer>실행 기록 &nbsp;").Append(Html(run)).Append("</footer></section>");
        page.Append("<section class='cases'>");
        if(Count(Outcome.Pass)==0) page.Append("<p class='noPass'>통과한 항목이 없어요.</p>");
        if(Count(Outcome.Fail)==0) page.Append("<p class='noFail'>실패한 항목이 없어요.</p>");
        if(Count(Outcome.Skip)==0) page.Append("<p class='noSkip'>건너뛴 항목이 없어요.</p>");
        foreach(int id in ids)
        {
            var r=GetResult(id);
            string label=r.Status==Outcome.Pass?"통과":r.Status==Outcome.Fail?"실패":"건너뜀";
            page.Append($"<details class='{r.Status}'><summary><span>M-{id:000}</span> ")
                .Append(Html(names.TryGetValue(id,out var name)?name:"")).Append($"<b>{label}</b></summary><pre>")
                .Append(Html(r.Detail)).Append("</pre></details>");
        }
        page.Append("</section><section class='fps'><h2>배터리 온도 · 전체 검사</h2>");
        if(batteryPoints.Count>0)
        {
            var first=batteryPoints[0];
            var last=batteryPoints.Last();
            page.Append("<div class='metrics'>");
            void Temperature(string name,double? value)=>page.Append($"<div>{name}<b>{Degrees(value)}</b></div>");
            Temperature("시작",StartTemp);
            Temperature("종료",last.temp);
            Temperature("최고",PeakTemp);
            Temperature("평균",MeanTemp);
            Temperature("시작 대비",last.temp-StartTemp);
            page.Append("</div><footer>Android 열 상태 ").Append(Heat(first.heat)).Append(" → ").Append(Heat(last.heat))
                .Append(" · 최고 ").Append(Heat(batteryPoints.Max(p=>p.heat)))
                .Append(" &nbsp; | &nbsp; ").Append(first.charging).Append(" → ").Append(last.charging)
                .Append("<br>시작·종료, 10초 간격 및 구간 종료 시 측정한 온도 중 유효한 값만 집계합니다. 미측정 값은 — 로 표시합니다.</footer>");
        }
        page.Append("<h2>연속 영업 시간별 기록</h2>")
            .Append("<div class='table'><table><thead><tr><th>구간</th><th>최소 FPS</th><th>평균 FPS</th><th>최고 FPS</th><th>Unity 메모리<br>(MiB)</th><th>배터리 온도</th><th>시작 대비</th><th>열 상태</th><th>충전 상태</th></tr></thead><tbody>");
        for(int i=0;i<CheckpointMinutes.Length;i++)
        {
            int from=i==0?0:CheckpointMinutes[i-1];
            page.Append($"<tr><th>{from}~{CheckpointMinutes[i]}분</th>");
            if(i<checkpoints.Count)
            {
                var point=checkpoints[i];
                var fps=point.frames.Split(',');
                var b=point.battery;
                page.Append($"<td>{fps[1]}</td><td>{fps[2]}</td><td>{(fps[3]==""?"—":fps[3])}</td><td>{point.memory}</td>")
                    .Append($"<td>{Degrees(b.temp)}</td><td>{Degrees(b.temp-StartTemp)}</td><td>{Heat(b.heat)}</td><td>{b.charging}</td>");
            }
            else page.Append("<td colspan='8'>미측정</td>");
            page.Append("</tr>");
        }
        page.Append("</tbody></table></div><footer>FPS는 구간 통계이며 메모리와 배터리는 구간 종료 시점 기준입니다. 온도 변화는 전체 검사 시작 시점과 비교합니다.</footer>")
            .Append("<h2>구간별 성능</h2><div class='table'><table><thead><tr><th>구간</th><th>프레임 수</th>")
            .Append("<th>최소 FPS</th><th>평균 FPS</th><th>최고 FPS</th><th>최장 지연<br>(ms)</th><th>100ms 초과<br>(회)</th></tr></thead><tbody>");
        void Row(string name,Meter m)
        {
            page.Append("<tr><th>").Append(Html(name)).Append("</th>");
            foreach(var value in m.Data.Split(',')) page.Append("<td>").Append(value==""?"—":value).Append("</td>");
            page.Append("</tr>");
        }
        Row("전체",all); Row("일반속도 플레이",play);
        foreach(var pair in meters) Row(pair.Key,pair.Value);
        page.Append("</tbody></table></div><footer>최고 FPS는 연속 1초 이동평균의 최고값입니다. 1초 미만이면 최고 FPS를 — 로 표시합니다.</footer></section></main></body></html>");
        File.WriteAllText(FileAt("report.html"),page.ToString(),new UTF8Encoding(false));
#if UNITY_ANDROID && !UNITY_EDITOR
        MobileReportLauncher.Pending=run;
#endif
    }

    const string ReportHeader=@"<!doctype html><html lang='ko'><head><meta charset='utf-8'>
<meta name='viewport' content='width=device-width,initial-scale=1,viewport-fit=auto'>
<meta http-equiv='Content-Security-Policy' content=""default-src 'none'; style-src 'unsafe-inline'"">
<title>수달카페 · 모바일 QA</title>
<style>
*{box-sizing:border-box}body{margin:0;background:#f4f6f2;color:#172f2d;font:15px/1.45 system-ui,sans-serif;word-break:keep-all;font-variant-numeric:tabular-nums}
header,nav,main{padding:0 4%}header{display:flex;justify-content:space-between;align-items:center;flex-wrap:wrap;padding-top:12px;padding-bottom:12px;background:#113d39;color:white}
strong{font-size:20px}small{color:#c3e4d9;font-size:13px}input{display:none}label,summary{cursor:pointer;touch-action:manipulation;-webkit-tap-highlight-color:rgba(12,123,100,.1)}
body{height:100vh;display:flex;flex-direction:column;overflow:hidden}
header,nav{flex-shrink:0}
nav{position:sticky;top:0;z-index:2;background:white;border-bottom:1px solid #d6dfd9;display:flex}
nav label{flex:1;min-height:46px;text-align:center;display:flex;justify-content:center;align-items:center;font-size:14px;font-weight:600;color:#526766;border-bottom:3px solid transparent}
#home:checked~nav [for=home],#all:checked~nav [for=all],#passed:checked~nav [for=passed],#failed:checked~nav [for=failed],#skipped:checked~nav [for=skipped],#fps:checked~nav [for=fps]{color:#00695e;border-color:#008577;background:#edf9f5}
main{width:100%;max-width:1120px;margin:0 auto;min-height:0;flex:1}section{height:100%;overflow:auto;padding:14px 0}section,.cases p,details{display:none}
#home:checked~main .home,#fps:checked~main .fps,#all:checked~main .cases,#passed:checked~main .cases,#failed:checked~main .cases,#skipped:checked~main .cases,
#all:checked~main details,#passed:checked~main .Pass,#passed:checked~main .noPass,#failed:checked~main .Fail,#skipped:checked~main .Skip,#failed:checked~main .noFail,#skipped:checked~main .noSkip{display:block}
.totals,.metrics{display:flex;gap:10px}.totals label,.metrics div{flex:1;display:flex;align-items:center;justify-content:space-between;border-radius:12px;font-weight:600;padding:9px 16px}
.Pass{color:#07644d;background:#d8f1e4}.Fail{color:#a92b39;background:#ffe3e2}.Skip{color:#88520e;background:#ffedc9}
.totals b{font-size:28px}h2{font-size:15px;margin:14px 0 6px}.metrics div{display:block;background:white;border:1px solid #dee4df;color:#4e6664;font-size:13px;white-space:nowrap}
.metrics b{display:block;font-size:22px;color:#193937}.metrics div:nth-child(2) b{color:#007663}
footer{color:#5b6c6b;font-size:12px;margin-top:12px;overflow-wrap:anywhere}
details{border-radius:9px;background:white!important;margin-bottom:6px;border:1px solid #dfe6e2}
summary{padding:13px 14px;font-weight:600;color:#203b37}summary span{color:#5b716d;font-size:13px;margin-right:8px}
summary b{float:right;color:#00664d}.Fail b{color:#ac2837}.Skip b{color:#89510c}
pre{white-space:pre-wrap;overflow-wrap:anywhere;font:14px/1.55 system-ui,sans-serif;padding:10px 16px;margin:0;color:#28423f;border-top:1px solid #e6ece9}
.table{overflow:auto;border-radius:10px;background:white}table{width:100%;border-spacing:0;font-size:13px;white-space:nowrap;text-align:right}
th,td{padding:11px 9px;border-bottom:1px solid #e3ebe6}tbody th,thead th:first-child{text-align:left;position:sticky;left:0;background:white}
thead th,thead th:first-child{background:#d9e8e1;color:#254944}.table:last-of-type tbody tr:nth-child(2) td{color:#007663;font-weight:bold}
@media(max-height:365px){header{padding-top:7px;padding-bottom:7px}section{padding:8px 0}.totals label,.metrics div{padding:5px 12px}h2{margin:6px 0 4px}}
@media(max-height:254px) and (min-width:541px){
header{padding-top:4px;padding-bottom:4px}strong{font-size:17px}nav label{min-height:40px}
#home:checked~main .home{display:grid;grid-template-columns:1fr 2.4fr;gap:12px;align-content:start}
.totals{flex-direction:column;gap:4px}.totals label{padding:3px 12px;font-size:14px}.totals b{font-size:18px}
.play h2{margin:0 0 4px;font-size:13px}.metrics{display:grid;grid-template-columns:1fr 1fr;gap:4px}
.metrics div{display:flex;align-items:center;font-size:12px;padding:4px 9px}.metrics b{font-size:17px}
footer{grid-column:1/-1;margin:0}}
nav label[for=skipped],nav label[for=fps]{flex:1.26}
@media(max-width:540px){header,main{padding-left:12px;padding-right:12px}nav{padding:0}nav label{font-size:12px}.metrics{flex-wrap:wrap}.metrics div{flex:1 1 42%}.totals label{flex-direction:column;padding:7px 2px}summary{font-size:13px;padding:13px 8px}summary span{margin-right:3px}summary b{float:none;display:block;padding-left:16px}}
</style></head><body>
<input type='radio' name='tab' id='home' checked><input type='radio' name='tab' id='all'><input type='radio' name='tab' id='passed'><input type='radio' name='tab' id='failed'>
<input type='radio' name='tab' id='skipped'><input type='radio' name='tab' id='fps'>";
}

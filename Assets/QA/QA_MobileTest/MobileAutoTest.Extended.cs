using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.UI;
using Obj = UnityEngine.Object;

// Android QA 전용. 운영 슬롯에 쓰지 않고 기존 시나리오가 만든 QA 데이터만 사용한다.
public partial class MobileAutoTest
{
    static readonly int[] orderSeconds={30,40,50,60,75,90,105,120,150,180};
    void CheckOrderClock(int day)
    {
        int i=Math.Min(day,10)-1;
        double end=(double)Get(gm,"_orderDeadline");
        double left=end-Time.timeAsDouble;
        Verify(177+i,!Yes(gm,"IsWaitingForTutorialServe") && Math.Abs(left-orderSeconds[i])<.01,
            $"{day}일차 신규 주문 구간 {left:F2}초 / 기대 {orderSeconds[i]}초");
        Verify(187,Math.Abs((double)Get(gm,"_closeDeadline")-end-15)<.01,$"{day}일차 주문 마감 후 정리 15초");
    }
    void CheckClosingBoundary()
    {
        Put(gm,"_orderDeadline",Time.timeAsDouble);
        Put(gm,"_closeDeadline",Time.timeAsDouble+15);
        int count=Int(gm,"ServedOrders");
        Call(gm,"RecordServedOrder",9,1,false);
        Verify(189,!Yes(gm,"IsTakingOrders") && Yes(gm,"IsClosing") && Yes(gm,"CanServeOrders")
            && Int(gm,"ServedOrders")==count+1,"마감 경계에서 신규 주문 중지, 잔여 주문 정산 가능");
        Put(gm,"_closeDeadline",Time.timeAsDouble);
        Call(gm,"Update");
        int balance=Int(gm,"Balance");
        Call(gm,"RecordServedOrder",9,1,false);
        Verify(190,Get(gm,"BusinessState").ToString()=="Closed" && !Yes(gm,"CanServeOrders")
            && balance==Int(gm,"Balance") && Int(gm,"ServedOrders")==count+1,"정리 종료 후 판매 차단");
    }

    static Type Locale=>Game("CLocale");
    static string Language=>(string)Get(Locale,"Language");
    static void LanguageTo(string code)=>Call(Locale,"SetLanguage",code);
    static void InEnglish(Action body)
    {
        string prior=Language;
        bool had=PlayerPrefs.HasKey("SudalCafe.Locale");
        try { LanguageTo("en"); Canvas.ForceUpdateCanvases(); body(); }
        finally
        {
            LanguageTo(prior);
            if(!had) { PlayerPrefs.DeleteKey("SudalCafe.Locale"); PlayerPrefs.Save(); }
        }
    }
    static long Bytes=>Profiler.GetTotalAllocatedMemoryLong();
    static string MemoryDelta(long before,long after)=>$"Unity 할당 {before/1048576d:F2} → {after/1048576d:F2} MiB";
    IEnumerator OptionsChecks()
    {
        var settings=Get(hero,"_audioSettings");
        if(RangeSelected(191,193) || AnyOf(200,263))
        {
            InEnglish(()=>{
                string Name()=>(string)Get(drinks[1],"Name");
                LanguageTo("ko");
                string ko=Name();
                LanguageTo("en");
                string en=Name();
                Verify(191,Language=="en" && !string.IsNullOrWhiteSpace(en) && en!=ko,"에스프레소 이름 "+ko+" → "+en);
                LanguageTo("ko");
                Verify(192,Language=="ko" && Name()==ko && ko!=en,"한국어 음료명 복귀");
                if(AnyOf(193,263))
                {
                    bool ok=true;
                    long start=Bytes;
                    for(int i=0;i<20;i++)
                    {
                        bool english=i%2==0;
                        LanguageTo(english?"en":"ko");
                        ok &= Name()==(english?en:ko);
                    }
                    Verify(193,ok && Language=="ko","언어 전환 20회와 음료명 확인");
                    Verify(263,ok,"언어 전환 20회 "+MemoryDelta(start,Bytes));
                }
                if(selected.Contains(200))
                {
                    var source=(IDictionary)Get(Locale,"_ko");
                    var translations=(IDictionary)Get(Locale,"_en");
                    var absent=source.Keys.Cast<string>().Where(k=>!string.IsNullOrWhiteSpace(source[k] as string)
                        && string.IsNullOrWhiteSpace(translations[k] as string)).ToList();
                    Verify(200,source.Count>0 && translations.Count>0 && absent.Count==0,
                        $"한국어 키 {source.Count}, 영어 누락 {absent.Count} "+string.Join(", ",absent.Take(6)));
                }
            });
        }
        if(RangeSelected(201,205))
        {
            bool supported=Yes(Game("CMobileDisplay"),"SupportsLightweight3D");
            if(!supported && selected.Contains(204)) Skip(204,"경량 3D 미지원 기기");
            bool Switch(string type,string flag,int times)
            {
                var target=Game(type);
                bool old=Yes(target,flag);
                try
                {
                    for(int k=0;k<times;k++)
                    {
                        bool next=k%2==0?!old:old;
                        Call(target,"Set"+flag,next);
                        if(Yes(target,flag)!=next) return false;
                    }
                    return true;
                }
                finally { if(Yes(target,flag)!=old) Call(target,"Set"+flag,old); }
            }
            bool Cycle(int times,int test)
            {
                bool ok=true;
                if(test==201 || test==205) ok &= Switch("CScreenFinish","BloomEnabled",times);
                if(test==202 || test==205) ok &= Switch("CRoomLighting","LightweightShadowsEnabled",times);
                if(test==203 || test==205) ok &= Switch("CSafeAreaMask","Enabled",times);
                if(supported && (test==204 || test==205)) ok &= Switch("CMobileDisplay","Lightweight3DEnabled",times);
                return ok;
            }
            for(int id=201;id<=205;id++)
            {
                if(!selected.Contains(id) || id==204 && !supported) continue;
                Probe(id,()=>Cycle(id==205?20:2,id),id==205?"지원 옵션별 20회 전환 후 복구":"옵션 상태 전환과 복구");
                yield return null;
            }
        }
        if(!RangeSelected(206,211)) yield break;
        Call(settings,"Open");
        try
        {
            var group=(CanvasGroup)Get(settings,"_settingsGroup");
            bool Quit()=>Yes(settings,"IsQuitConfirmationOpen");
            bool Modal()=>((GameObject)Get(settings,"_modal")).activeSelf;
            var button=(Button)Get(settings,"_quitButton");
            if(RangeSelected(206,210))
            {
                Click(button);
                Verify(206,Quit() && Modal(),"종료 확인창 표시");
                Verify(209,Quit() && !group.interactable && !group.blocksRaycasts && !button.IsInteractable(),"설정 입력 차단");
                var panel=Get(settings,"_quitConfirmation");
                for(int n=0;n<4;n++) Call(settings,"OpenQuitConfirmation");
                Verify(208,Quit() && panel==Get(settings,"_quitConfirmation"),"5회 요청 후 동일한 종료창");
                Click((Button)Get(settings,"_quitCancelButton"));
                Verify(207,!Quit() && Modal() && group.interactable && group.blocksRaycasts,"취소 후 설정 입력 복원");
                if(selected.Contains(210))
                {
                    Click(button);
                    bool visible=Quit();
                    Call(settings,"HandleBack",true);
                    Verify(210,visible && !Quit() && Modal(),"뒤로가기로 종료 확인만 취소");
                }
            }
            if(selected.Contains(211))
            {
                Begin(211,"언어 목록 뒤로가기");
                // 첫 활성화 직후 TMP_Dropdown.Start에서 페이드 처리를 초기화한다.
                yield return null;
                var dropdown=(TMP_Dropdown)Get(settings,"_languageDropdown");
                int value=dropdown.value;
                dropdown.Show();
                bool shown=dropdown.IsExpanded;
                Call(settings,"HandleBack",true);
                yield return new WaitForSecondsRealtime(.5f);
                Verify(211,shown && !dropdown.IsExpanded && dropdown.value==value && Modal(),"언어 목록만 닫기");
            }
        }
        finally { Call(settings,"CancelQuit"); Call(settings,"Close"); }
        yield return null;
    }
    void CheckModeMenu()
    {
        var menu=Get(ui,"Menu");
        bool Normal()=>Yes(menu,"IsOpen") && Get(menu,"SelectedStageId")==null && ((Button)Get(menu,"_startButton")).IsInteractable();
        Verify(212,Normal(),"기본 선택과 시작 버튼");
        var trick=(Button)Get(menu,"_trickButton");
        Verify(213,!Yes(gm,"IsTrickCafeUnlocked") && !trick.interactable &&
            ((Image)Get(menu,"_trickPreview")).sprite && FitsLabel((TMP_Text)Get(menu,"_trickStatus")),"잠금 아이콘과 안내");
        Verify(214,!Try(gm,"CanSelectTrickCafeStage","qa-locked") && !trick.IsInteractable() && Normal(),"잠금 스테이지 차단");
        int day=Int(gm,"CurrentDay"),cash=Int(gm,"Balance");
        int loops=selected.Contains(216)?10:selected.Contains(215)?1:0;
        for(int i=0;i<loops;i++)
        {
            Call(hero,"CancelBusinessMenu");
            bool closed=!Yes(menu,"IsOpen") && Int(gm,"CurrentDay")==day && Int(gm,"Balance")==cash;
            Verify(215,closed,"취소 후 일차와 잔액 불변");
            Call(hero,"TryStartBusiness");
            Verify(216,closed && Normal(),$"영업 창 취소 및 재진입 {i+1}회");
        }
    }
    void EnglishOrders()
    {
        InEnglish(()=>{
            var speech=Items(orders,"_orderLabels").Cast<TMP_Text>().First();
            var name=Items(orders,"_customerNames").Cast<TMP_Text>().First();
            string text=speech.text, who=name.text;
            int n=0; var bad=new List<string>();
            try
            {
                foreach(var g in Guests)
                {
                    var data=Get(g,"CustomerData");
                    name.text=(string)Get(data,"CustomerName");
                    foreach(var order in Items(data,"Orders"))
                    {
                        speech.text=(string)Call(data,"GetOrderSpeech",order);
                        if(!FitsLabel(name) || !FitsLabel(speech)) bad.Add(name.text);
                        n++;
                    }
                }
                Verify(195,Language=="en" && n>=128 && bad.Count==0,$"영어 주문 {n}건, 잘림 {bad.Count} "+string.Join("/",bad.Take(5)));
            }
            finally { speech.text=text; name.text=who; }
        });
    }
    void EnglishRecipes()
    {
        InEnglish(()=>{
            var book=Get(ui,"RecipeBook");
            Call(hero,"TryOpenRecipeBook");
            try
            {
                Canvas.ForceUpdateCanvases();
                var cards=Items(book,"_cards").Where(c=>((GameObject)Get(c,"Root")).activeInHierarchy).ToArray();
                Verify(199,Yes(book,"IsOpen") && cards.Length>0 && cards.All(c=>FitsLabel((TMP_Text)Get(c,"Name"))
                    && FitsLabel((TMP_Text)Get(c,"Ingredients"))),$"표시 중인 영어 레시피 {cards.Length}장");
            }
            finally { Call(hero,"CloseRecipeBook"); }
        });
    }
    void LanguageProgress()
    {
        int cash=Int(gm,"Balance"),day=Int(gm,"CurrentDay");
        var before=FriendStates();
        string prior=Language;
        bool SameProgress()=>cash==Int(gm,"Balance") && day==Int(gm,"CurrentDay") && before.SequenceEqual(FriendStates());
        bool kept=false;
        InEnglish(()=>{ kept=Language=="en" && SameProgress(); });
        Verify(194,kept && Language==prior && SameProgress(),"영어 전환 및 원래 언어 복원 후 잔액·일차·단골 기록");
    }

    void EnglishPanel(int id)
    {
        InEnglish(()=>{
            if(id==196)
            {
                var dialogue=Get(ui,"GuestDialogue");
                var label=(TMP_Text)Get(dialogue,"_line");
                string original=label.text;
                int n=0,bad=0;
                try
                {
                    foreach(var g in Guests.Where(x=>Yes(Get(x,"CustomerData"),"IsSpecialCustomer")))
                    {
                        var data=Get(g,"CustomerData");
                        var lines=Items(data,"RegularFirstDialogue").Concat(Items(data,"RegularRepeatDialogue").SelectMany(seq=>Items(seq,"Lines")));
                        foreach(string line in lines)
                        {
                            if(string.IsNullOrWhiteSpace(line)) continue;
                            label.text=(string)Call(Locale,"Translate",line);
                            if(!FitsLabel(label)) bad++;
                            n++;
                        }
                    }
                    Verify(196,n>0 && bad==0,$"단골 첫 대화·반복 대사 {n}줄 중 잘림 {bad}");
                }
                finally { label.text=original; }
            }
            if(id==197)
            {
                Call(hero,"TryOpenFriendNotebook");
                try
                {
                    var note=Get(ui,"FriendNotebook");
                    Check(note!=null && Yes(note,"IsOpen"),"영문 친구 노트 열기 실패");
                    bool ok=true;
                    for(int i=0;i<8;i++)
                    {
                        Call(note,"ShowFriend",i);
                        Canvas.ForceUpdateCanvases();
                        ok &= FitsLabel((TMP_Text)Get(note,"_name")) && Items(note,"_drinks").All(d=>FitsLabel((TMP_Text)Get(d,"Name")));
                    }
                    Verify(197,ok,"영어 친구 노트 8명 이름과 음료명");
                }
                finally { Call(hero,"CloseFriendNotebook"); }
            }
            if(id==198)
            {
                Call(hero,"TryOpenAchievementBoard");
                try
                {
                    var board=Get(ui,"AchievementBoard");
                    Check(board!=null && Yes(board,"IsOpen"),"영문 도장판 열기 실패");
                    bool ok=true;
                    for(int tab=0;tab<3;tab++)
                    {
                        Call(board,"SelectTab",tab);
                        Canvas.ForceUpdateCanvases();
                        ok &= Items(board,"_stamps").All(s=>FitsLabel((TMP_Text)Get(s,"Title")) && FitsLabel((TMP_Text)Get(s,"Condition")));
                    }
                    Verify(198,ok,"영어 도장 3개 탭 제목과 조건");
                }
                finally { Call(hero,"CloseAchievementBoard"); }
            }
        });
    }

    void CheckFeverTiers()
    {
        Begin(218,"피버 단계별 수치");
        var levels=(int[])Get(gm,"_upgradeLevels");
        int index=Convert.ToInt32(Kind("ECafeUpgrade","Fever"));
        int old=levels[index], cash=Int(gm,"Balance"),day=Int(gm,"CurrentDay");
        bool Near(string field,double expected)=>Math.Abs(Convert.ToDouble(Get(gm,field))-expected)<.001;
        try
        {
            for(int i=0;i<3;i++)
            {
                string label=$"피버 {i+1}단계 ";
                levels[index]=i+1;
                OpenFast();
                Verify(230,!Yes(gm,"IsFeverActive") && Int(gm,"_feverCharge")==0 && Near("FeverTimeLeft",0),label+"개점 초기화");
                Call(gm,"RecordServedOrder",9,1,false);
                int normal=Int(gm,"_feverCharge");
                Verify(218,normal==1000+250*i,label+"일반 충전 "+normal);
                Verify(221,!Try(gm,"TryActivateFever") && Int(gm,"_feverCharge")==normal,label+"충전 부족");
                Call(gm,"RecordServedOrder",9,1,true);
                int bonus=Int(gm,"_feverCharge")-normal;
                Verify(219,bonus==1500+375*i,label+"최소 반사 충전 "+bonus);
                for(int j=0;j<12;j++) Call(gm,"RecordServedOrder",9,1,false);
                Verify(220,Int(gm,"_feverCharge")==10000 && Near("FeverProgress",1),label+"게이지 상한");
                bool on=Try(gm,"TryActivateFever");
                var end=(double)Get(gm,"_feverDeadline");
                Verify(222,on && !Try(gm,"TryActivateFever") && (double)Get(gm,"_feverDeadline")==end,label+"중복 실행 차단");
                int seconds=new[]{15,20,30}[i];
                Verify(223,on && Math.Abs(end-Time.timeAsDouble-seconds)<.01,label+seconds+"초");
                int balance=Int(gm,"Balance"),tip=new[]{2,3,5}[i];
                Call(gm,"RecordServedOrder",9,1,false);
                Verify(224,on && Int(gm,"Balance")-balance==(int)Call(gm,"GetEffectiveSellPrice",9)+tip,label+"팁 "+tip+"G");
                Verify(225,on && Near("CupLaunchSpeedMultiplier",new[]{1.15,1.25,1.5}[i]),label+"발사 배율");
                Verify(226,on && Near("CustomerOrderInterval",2.5-.5*i),label+"주문 간격");
                Put(gm,"_feverDeadline",Time.timeAsDouble);
                Verify(227,on && Near("CupLaunchSpeedMultiplier",1),label+"만료 후 속도");
                Verify(228,on && Near("CustomerOrderInterval",3),label+"만료 후 3초");
                Put(gm,"_feverDeadline",end);
                bool during=Yes(gm,"IsFeverActive");
                Call(gm,"CloseBusiness");
                Verify(229,during && !Yes(gm,"IsFeverActive") && !Yes(gm,"CanServeOrders"),label+"마감 시 종료");
            }
            OpenFast();
            Verify(230,!Yes(gm,"IsFeverActive") && Int(gm,"_feverCharge")==0 && Near("FeverTimeLeft",0),"다음 영업 피버 초기화");
        }
        finally
        {
            Call(gm,"CloseBusiness");
            levels[index]=old;
            Put(gm,"Balance",cash);
            Put(gm,"CurrentDay",day);
        }
    }

    object Special(string furniture)=>Guests.First(g=>(string)Get(Get(g,"CustomerData"),"PreferredFurnitureId")==furniture);
    static bool Delta(object g,double amount)
    {
        double prior=(double)Get(g,"Affinity");
        return ServeFriend(g) && (double)Get(g,"Affinity")==prior+amount;
    }
    object[] Instruments=>Enum.GetValues(Game("EBandInstrument")).Cast<object>().ToArray();
    bool Enabled(object id)=>Try(Sound,"IsBandInstrumentEnabled",id);
    void Enable(object id,bool on)=>Call(Sound,"SetBandInstrumentEnabled",id,on);
    void AffinityBefore()
    {
        // 이 시점에는 피아노만 배치되어 있다.
        Probe(231,()=>Delta(Special("bookshelf"),1),"책장 미설치 보리 +1");
        Probe(233,()=>Yes(Call(gm,"FindFurniture","piano"),"placed") && Delta(Special("violin"),1),"피아노만 있을 때 바이올린 선호 손님 +1");
        Probe(234,()=>{
            var bori=Special("bookshelf");
            for(int i=0;i<10 && !Yes(bori,"HasMaxAffinity");i++) if(!ServeFriend(bori)) return false;
            return Yes(bori,"NeedsPreferredFurniture") && !Yes(bori,"IsRegular");
        },"배치 전 호감도 최대");
        Probe(239,()=>Instruments.All(id=>{
            Enable(id,true);
            return !Try(Sound,"IsBandInstrumentUnlocked",id) && !Enabled(id);
        }),"잠긴 악기 4종 활성화 거부");
    }
    void AffinityAfter(object[] special)
    {
        Probe(232,()=>special.Length==8 && Delta(Special("piano"),2.5),"피아노 설치 후 소담 +2.5");
        Probe(234,()=>{
            var g=Special("bookshelf");
            bool started=Try(g,"TryStartOrder",0);
            return started && Yes(g,"IsRegular") && Try(g,"TryServe",Get(Get(g,"CurrentOrder"),"CustomerOrder"));
        },"책장 설치 후 다음 주문에서 단골 등록");
    }
    void DialogueChecks(object[] special)
    {
        var lines=new List<string>();
        string Next(object guest)
        {
            object[] args={false,lines,null};
            return Try(guest,"TryGetDialogue",args)?args[2].ToString():"Empty";
        }
        Probe(235,()=>special.Length==8 && special.All(g=>Try(Progress,"HasSeenRegularFirstDialogue",GuestId(g))
            && Next(g)=="None" && lines.Count>0),"단골 8명 첫 대화 완료 후 반복 대화");
        if(!RangeSelected(236,238)) return;
        var guest=Special("piano");
        var source=(Obj)Get(guest,"CustomerData");
        var clone=Obj.Instantiate(source);
        var snapshot=Call(Progress,"Capture");
        bool heard=Yes(guest,"_heardPerformance");
        try
        {
            const string marker="QA 연주 대사";
            Put(clone,"_firstPerformanceDialogue",new List<string>{marker});
            Put(guest,"_customerData",clone);
            Put(guest,"_heardPerformance",false);
            Verify(238,Next(guest)!="FirstPerformance" && !lines.Contains(marker),"QA 임시 대사 / 연주 미감상");
            Call(guest,"ReportHeardPerformance");
            bool first=Next(guest)=="FirstPerformance" && lines.SequenceEqual(new[]{marker});
            Verify(236,first,"QA 임시 대사 / 최초 감상 분기");
            if(first) Call(guest,"CompleteDialogue",Kind("EGuestDialogueCompletion","FirstPerformance"));
            Verify(237,first && Try(Progress,"HasSeenFirstPerformanceDialogue",GuestId(guest))
                && Next(guest)!="FirstPerformance" && !lines.Contains(marker),"QA 임시 대사 / 재출력 차단");
        }
        finally
        {
            Put(guest,"_customerData",source);
            Put(guest,"_heardPerformance",heard);
            Call(Progress,"Restore",snapshot);
            Obj.Destroy(clone);
        }
    }
    void CheckInstrumentUnlock(ref object muted)
    {
        if(muted!=null) return;
        muted=Instruments.FirstOrDefault(Enabled);
        if(muted!=null) Enable(muted,false);
    }
    void BandChecks(object muted)
    {
        var ids=Instruments;
        Verify(245,muted!=null && !Enabled(muted) && ids.Count(Enabled)==3,"이후 3종 해금에도 먼저 끈 악기 유지");
        if(muted!=null) Enable(muted,true);
        var original=ids.Select(Enabled).ToArray();
        try
        {
            for(int mask=0;mask<16;mask++)
            {
                int n=0;
                for(int j=0;j<ids.Length;j++)
                {
                    bool on=(mask&(1<<j))!=0;
                    if(on) n++;
                    Enable(ids[j],on);
                }
                bool ok=ids.Length==4 && ids.Select((id,j)=>Enabled(id)==((mask&(1<<j))!=0)).All(x=>x);
                if(n>=2) Verify(238+n,ok,$"악기 {n}종 조합 {mask}");
                if(n==0) Verify(244,ok,"전체 끄기");
            }
            foreach(var id in ids)
            {
                Enable(id,false);
                Verify(243,!Enabled(id) && ids.Count(Enabled)==3,id+"만 끄기");
                Enable(id,true);
            }
        }
        finally { for(int j=0;j<ids.Length;j++) Enable(ids[j],original[j]); }
    }
    void SlotPreferenceChecks()
    {
        Type io=Game("CSaveManager");
        string key=(string)Get(io,"LastSlotKey");
        bool had=PlayerPrefs.HasKey(key);
        int prior=PlayerPrefs.GetInt(key);
        try
        {
            Probe(246,()=>new[]{2,3,1}.All(i=>{ Call(io,"RememberStartedSlot",i); return Int(io,"LastStartedSlot")==i; }),"마지막 시작 슬롯 설정값 2→3→1");
            Probe(247,()=>{
                int valid=Int(io,"LastStartedSlot");
                foreach(int bad in new[]{-1,0,4,int.MaxValue})
                {
                    if(Try(io,"IsValidSlot",bad)) return false;
                    Call(io,"RememberStartedSlot",bad);
                    if(Int(io,"LastStartedSlot")!=valid) return false;
                }
                return true;
            },"범위 밖 번호 거부");
        }
        finally
        {
            if(had) PlayerPrefs.SetInt(key,prior); else PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }
    }
    void InvalidSaves()
    {
        bool Valid(object d)=>Try(gm,"ValidateCheckpoint",d,Slots,null);
        void Reject(int id,Action<object> alter,string message)
        {
            Probe(id,()=>{
                var copy=ReadSave(save);
                if(!Valid(copy)) return false;
                alter(copy);
                return !Valid(copy);
            },"메모리 사본 거부 / "+message);
        }
        Reject(248,x=>Put(x,"balance",-1),"잔액 -1");
        Reject(249,x=>Put(x,"completedDays",int.MaxValue),"일차 정수 상한");
        Reject(250,x=>((IDictionary)Get(x,"upgrades"))[Kind("ECafeUpgrade","DrinkPrice")]=4,"판매가 강화 4단계");
        Reject(251,x=>{ var users=(IList)Get(x,"customers"); users.Add(users[0]); },"손님 중복");
        Reject(252,x=>Put(Items(x,"machines").First(m=>Int(m,"machineId")>0),"machineId",999999),"없는 기계");
        Reject(253,x=>Put(Items(x,"furniture").First(f=>Yes(f,"placed")),"x",9999),"가구 영역 이탈");
        Reject(254,x=>Put(x,"machines",null),"기계 목록 누락");
    }

    bool frameDistribution,sampleMemory;
    long peakBytes;
    readonly Dictionary<string,int> errorCounts=new Dictionary<string,int>();
    void ExtraPerformanceReport()
    {
        if(frameDistribution && samples.Count>0)
        {
            Verify(256,true,$"일반속도 {samples.Count}프레임 평균 {samples.Average()*1000:F2}ms");
            foreach(int fps in new[]{30,20})
            {
                int low=samples.Count(t=>t>1d/fps+1e-7);
                Verify(fps==30?257:258,true,$"{fps} FPS 미만 {low}/{samples.Count} ({100d*low/samples.Count:F2}%)");
            }
            int stalls=samples.Count(x=>x>=1d);
            Verify(259,stalls==0,$"일반속도 1초 이상 지연 {stalls}회");
        }
        Verify(260,peakBytes>0,$"프레임 표본 최대 Unity 할당 {peakBytes/1048576d:F2} MiB");
        Verify(265,errorCounts.Count==0,errorCounts.Count==0?"오류·예외 0건":string.Join(", ",errorCounts.Select(kv=>kv.Key+" "+kv.Value+"건")));
    }
    void ManufactureMemory()
    {
        var recipes=drinks.Values.ToArray();
        long start=Bytes;
        int made=0;
        for(int i=0;i<100;i++) if(Make(recipes[i%recipes.Length])) made++;
        Call(Get(shoot,"_drinkMaker"),"ClearIngredients");
        Verify(261,made==100,$"제조 판정 {made}/100 "+MemoryDelta(start,Bytes));
    }
    static int SceneObjects()=>Resources.FindObjectsOfTypeAll<GameObject>().Count(x=>x.scene.IsValid());
    IEnumerator PopupObjects()
    {
        var settings=Get(hero,"_audioSettings");
        var modal=(GameObject)Get(settings,"_modal");
        bool ok=true;
        int before=SceneObjects();
        for(int i=0;i<100;i++)
        {
            Call(settings,"Open"); ok &= modal.activeSelf;
            Call(settings,"Close"); ok &= !modal.activeSelf;
            yield return null;
        }
        yield return null;
        int after=SceneObjects();
        Verify(262,ok,$"설정창 100회 씬 객체 {before} → {after} (변화 {after-before})");
    }
    IEnumerator FurnitureObjects()
    {
        yield return null;
        int before=SceneObjects();
        bool ok=true;
        for(int i=0;i<20;i++)
        {
            ok &= Try(gm,"TryStoreFurniture","piano");
            yield return null;
            ok &= Place("piano",-30,-14,1);
            yield return null;
        }
        yield return null;
        int after=SceneObjects();
        Verify(264,ok,$"피아노 회수·재배치 20회 씬 객체 {before} → {after} (변화 {after-before})");
    }
}

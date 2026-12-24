#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UObj = UnityEngine.Object;

namespace SudalCafeQA
{
    [TestFixture]
    public sealed class 메인빌드씬_자동검증
    {
        const string ScenePath = "Assets/Scenes/MainBuildScene.unity";
        const string Root = "Assets/Resources/SODatas/";
        const string CanvasPath = "Assets/Resources/Prefabs/UI/TotalUICanvas.prefab";

        static UObj Asset(string path)
        {
            var value = AssetDatabase.LoadMainAssetAtPath(path);
            Assert.IsTrue(value != null, "에셋을 찾을 수 없습니다. " + path);
            return value;
        }

        static SerializedProperty Field(SerializedObject so, string key)
        {
            var p = so.FindProperty(key);
            Assert.IsNotNull(p, "직렬화 필드 확인 " + key);
            return p;
        }

        // 게임 스크립트가 기본 Assembly-CSharp에 있어도 테스트 전용 asmdef에서 실행 가능.
        static object Prop(object obj, string property)
        {
            var info = obj.GetType().GetProperty(property, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.IsNotNull(info, "프로퍼티 확인 " + property);
            return info.GetValue(obj, null);
        }

        static object Run(object obj, string method, params object[] args)
        {
            var type = obj as Type ?? obj.GetType();
            var flags = BindingFlags.Public | BindingFlags.NonPublic |
                (obj is Type ? BindingFlags.Static : BindingFlags.Instance);
            var fn = type.GetMethod(method, flags);
            Assert.IsNotNull(fn, "메서드 확인 " + method);
            return fn.Invoke(obj is Type ? null : obj, args);
        }

        static MonoBehaviour ComponentOf(IEnumerable<GameObject> roots, string type)
        {
            var items = roots.SelectMany(r => r.GetComponentsInChildren<MonoBehaviour>(true))
                .Where(c => c != null && c.GetType().Name == type).ToArray();
            Assert.AreEqual(1, items.Length, type + " 구성 요소 수");
            return items[0];
        }

        static GameObject[] SceneRoots()
        {
            // EditMode가 활성화하는 임시 씬 대신 열려 있는 검수 대상 씬을 찾는다.
            Scene scene = SceneManager.GetSceneByPath(ScenePath);
            Assert.IsTrue(scene.IsValid() && scene.isLoaded,
                "MainBuildScene이 열려 있지 않습니다. 다음 씬을 열고 다시 실행하세요. " + ScenePath);
            return scene.GetRootGameObjects();
        }

        [TestCase("06_Dal", "Temp_Dal", "Temp_Dal")]
        [TestCase("07_Bangul", "Temp_Bangul", "Temp_Bangul")]
        [TestCase("08_Nokdu", "Temp_Nokdu", "Temp_Nokdu")]
        [TestCase("09_Podo", "Temp_Podo", "Temp_Podo")]
        [TestCase("12_Bitsol", "Temp_Bitsol", "Temp_Bitsol")]
        [TestCase("13_Dodam", "Temp_Dodam", "Temp_Dodam")]
        [TestCase("14_Miru", "Temp_Miru", "Temp_Miru")]
        [TestCase("52_Bori", "BoriActor", "BoriActor")]
        [TestCase("54_Gureum", "WolfActor_Lite", "WolfActor")]
        public void 손님_모델과_초상화_연결(string key, string model, string portrait)
        {
            var guest = new SerializedObject(Asset(Root + "CustomerSO/" + key + ".asset"));
            var actor = Field(guest, "_actorPrefab").objectReferenceValue as Component;
            var face = Field(guest, "_faceIcon").objectReferenceValue as Sprite;
            Assert.IsTrue(actor != null && face != null, key + " 모델 또는 초상화 누락");
            Assert.AreEqual("Assets/Resources/Prefabs/" + model + ".prefab", AssetDatabase.GetAssetPath(actor.gameObject));
            Assert.AreEqual("Assets/Resources/Images/CustomerFaces/" + portrait + ".png", AssetDatabase.GetAssetPath(face));
            var renderers = actor.GetComponentsInChildren<Renderer>(true);
            Assert.IsTrue(renderers.Length > 0 && renderers.All(r => r.sharedMaterials.All(m => m != null)),
                key + " 렌더러 또는 재질 누락");
        }

        [Test]
        public void TC_001_빌드_첫_활성_씬()
        {
            Asset(ScenePath);
            var first = EditorBuildSettings.scenes.FirstOrDefault(s => s.enabled);
            Assert.IsNotNull(first, "활성화된 빌드 씬이 없습니다.");
            Assert.AreEqual(ScenePath, first.path, "기본 빌드 목록을 확인하세요. 별도 빌드 절차는 기록을 따로 대조하세요.");
        }

        [Test]
        public void TC_009_테마와_가구_대화_연결()
        {
            var roots = SceneRoots();
            var theme = ComponentOf(roots, "CCafeTheme");
            var otter = ComponentOf(roots, "CCafeOtter");
            Assert.IsTrue(theme.enabled && theme.gameObject.activeInHierarchy);
            Assert.AreEqual(otter, Field(new SerializedObject(theme), "_otter").objectReferenceValue);
            Assert.IsTrue(Field(new SerializedObject(otter), "_enableFurnitureAndDialogue").boolValue);
        }

        [Test]
        public void TC_015_영업시간과_안내설정()
        {
            var gm = new SerializedObject(ComponentOf(SceneRoots(), "CGameManager"));
            var errors = new List<string>();
            if (!Field(gm, "_useOpeningTutorial").boolValue)
                errors.Add("초반 영업 안내가 꺼져 있습니다.");

            void CheckSeconds(string label, string key, float expected)
            {
                float actual = Field(gm, key).floatValue;
                if (actual != expected)
                    errors.Add($"{label} ({key}) 기대 {expected}초, 실제 {actual}초");
            }

            CheckSeconds("1일차", "_firstDayDuration", 30);
            CheckSeconds("2일차", "_secondDayDuration", 40);
            CheckSeconds("3일차", "_thirdDayDuration", 50);
            CheckSeconds("4일차", "_fourthDayDuration", 60);
            CheckSeconds("5일차", "_fifthDayDuration", 75);
            CheckSeconds("6일차", "_sixthDayDuration", 90);
            CheckSeconds("7일차", "_seventhDayDuration", 105);
            CheckSeconds("8일차", "_eighthDayDuration", 120);
            CheckSeconds("9일차", "_ninthDayDuration", 150);
            CheckSeconds("10일차 이후", "_businessDuration", 180);
            CheckSeconds("마감 정리", "_closingDuration", 15);
            Assert.IsEmpty(errors, string.Join(Environment.NewLine, errors));
        }

        // 음료 파일명, 화면 이름, 기본가, 기본 재료, 마지막 토핑
        static readonly string[][] Drinks =
        {
            new[] { "00_Water", "물", "4", "01_Water", "" },
            new[] { "01_Espresso", "에스프레소", "9", "02_Espresso", "" },
            new[] { "02_Milk", "우유", "6", "03_Milk", "" },
            new[] { "03_Americano", "아메리카노", "12", "02_Espresso,01_Water", "" },
            new[] { "04_Cafelatte", "카페라떼", "16", "02_Espresso,03_Milk", "" },
            new[] { "05_Cappuchino", "카푸치노", "19", "02_Espresso,04_SteamedMilk", "" },
            new[] { "06_SteamedMilk", "스팀밀크", "8", "04_SteamedMilk", "" },
            new[] { "07_CafeMocha", "카페 모카", "24", "02_Espresso,03_Milk,05_Chocolate", "06_WhippedCream" },
            new[] { "08_EspressoConPanna", "콘파냐", "20", "02_Espresso", "06_WhippedCream" },
            new[] { "09_MatchaLatte", "말차 라떼", "21", "07_Matcha,03_Milk", "" },
            new[] { "10_CoffeeSoda", "커피 소다", "15", "02_Espresso,08_SodaWater", "" },
            new[] { "11_SparklingWater", "탄산수", "6", "08_SodaWater", "" },
            new[] { "12_ChocolateLatte", "초코라떼", "18", "03_Milk,05_Chocolate", "" },
            new[] { "13_Einspanner", "아인슈페너", "24", "02_Espresso,01_Water", "06_WhippedCream" },
            new[] { "14_BlackTea", "홍차", "11", "09_BlackTea", "" },
            new[] { "15_MilkTea", "밀크티", "18", "09_BlackTea,03_Milk", "" },
            new[] { "16_DirtyMatcha", "더티 말차", "27", "07_Matcha,03_Milk,02_Espresso", "" },
            new[] { "17_IcedTea", "아이스티", "11", "10_IcedTea", "" },
            new[] { "18_LemonIcedTea", "레몬 아이스티", "16", "10_IcedTea,11_LemonJuice", "" },
            new[] { "19_LemonSoda", "레몬소다", "13", "08_SodaWater,11_LemonJuice", "" },
            new[] { "20_StrawberryMilk", "딸기우유", "16", "03_Milk,13_StrawberryJuice", "" },
            new[] { "21_BananaMilk", "바나나우유", "16", "03_Milk,12_BananaJuice", "" },
            new[] { "22_EspressoIcedTea", "아샷추", "19", "10_IcedTea,02_Espresso", "" },
            new[] { "23_StrawberryMatchaLatte", "딸기 말차 라떼", "24", "13_StrawberryJuice,07_Matcha,03_Milk", "" },
            new[] { "24_LemonTeaSoda", "레몬 티소다", "22", "11_LemonJuice,10_IcedTea,08_SodaWater", "" },
            new[] { "25_StrawberryCreamLatte", "딸기 크림라떼", "20", "03_Milk,13_StrawberryJuice", "06_WhippedCream" },
            new[] { "26_CreamMilkTea", "크림 밀크티", "22", "09_BlackTea,03_Milk", "06_WhippedCream" },
        };

        static UObj Drink(int id)
        {
            return Asset(Root + "DrinkSO/" + Drinks[id][0] + ".asset");
        }

        static UObj[] Ingredients(string csv)
        {
            return csv.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => Asset(Root + "IngredientSO/" + x + ".asset")).ToArray();
        }

        public static IEnumerable 음료목록()
        {
            for (int i = 0; i < Drinks.Length; i++)
                yield return new TestCaseData(i).SetName("TC_" + (131 + i) + "_" + Drinks[i][1] + "_가격과_레시피");
        }

        [TestCaseSource(nameof(음료목록))]
        public void 음료판정(int id)
        {
            var recipe = Drinks[id];
            var drink = Drink(id);
            Assert.AreEqual(id, Prop(drink, "Id"));
            Assert.AreEqual(recipe[1], Prop(drink, "DisplayName"));
            Assert.AreEqual(int.Parse(recipe[2]), Prop(drink, "SellPrice"), "기본 판매가");
            UObj[] items = Ingredients(recipe[3]), last = Ingredients(recipe[4]);
            CollectionAssert.AreEquivalent(items, (IEnumerable)Prop(drink, "Ingredients"), "기본 재료");
            CollectionAssert.AreEqual(last, (IEnumerable)Prop(drink, "FinishingIngredients") ?? new UObj[0], "토핑");
            var type = drink.GetType();
            Run(type, "Build", true);
            var cup = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(items[0].GetType()));
            foreach (var item in items.Reverse()) cup.Add(item);
            if (last.Length > 0)
            {
                Assert.AreNotEqual(drink, Run(type, "FindMatch", cup), "토핑 전에 완성 처리됨");
                Assert.AreEqual(drink, Run(type, "FindHandToppingRecipe", cup, last[0]));
                foreach (var item in last) cup.Add(item);
            }
            Assert.AreEqual(drink, Run(type, "FindMatch", cup), "역순 재료 조합 판정");
            int n = items.Length;
            foreach (int count in new[] { n - 1, n, 2 * n - 1, 2 * n })
                Assert.AreEqual(count >= n && count < 2 * n, Run(drink, "IsMinimumBounce", count), "반사 횟수 " + count);
        }

        // 파일명, 이름, 손님 번호, 주문 음료 ID 목록, 특별 손님 대사
        static readonly string[][] Guests =
        {
            new[] { "00_Naru", "나루", "1", "0,1,2,9,11,13,17,23" },
            new[] { "01_Tori", "토리", "2", "1,4,5,7,8,14,20,25" },
            new[] { "02_Maru", "마루", "3", "1,3,4,10,12,15,16,22" },
            new[] { "06_Dal", "달이", "7", "0,2,4,6,7,21,23,26" },
            new[] { "07_Bangul", "방울", "8", "1,2,5,8,9,15,18,21" },
            new[] { "08_Nokdu", "녹두", "9", "0,1,3,6,14,17,19,24" },
            new[] { "09_Podo", "포도", "10", "0,1,3,5,10,11,18,26" },
            new[] { "11_Hanul", "한울", "11", "2,4,7,12,13,19,24,25" },
            new[] { "12_Bitsol", "빛솔", "12", "2,3,9,12,14,20,23,26" },
            new[] { "13_Dodam", "도담", "13", "1,3,8,10,13,16,19,22" },
            new[] { "14_Miru", "미르", "14", "0,4,6,11,15,17,21,24" },
            new[] { "51_Sodam", "소담", "51", "1,3,10,5,14", "오늘은 커피 본연의 맛만 즐기고 싶네요. 진하게 한 잔 부탁드려요.", "커피에 물만 더해서 주세요. 오래 두고 마시려고요.", "커피에 탄산수를 더해 주실래요? 톡톡 터지는 소리가 좋거든요.", "따뜻하게 거품을 낸 우유를 커피에 섞어 주세요.", "오늘은 커피 대신 향긋한 홍차 한 잔 부탁드려요." },
            new[] { "52_Bori", "보리", "52", "2,12,7,22,8", "오늘은 든든하게 우유 한 잔만 줘.", "달콤한 초코우유 한 잔만 줄래?", "오늘은 우유 넣은 커피에도 초코를 섞어 마시고 싶어. 위에 휘핑도 얹어줘.", "아이스티에 샷 추가도 괜찮아?", "진한 커피에 달콤한 휘핑만 얹어 줄래?" },
            new[] { "53_Hodu", "호두", "53", "3,4,10,17,19", "산책하다 들렀어! 커피에 물을 섞어서 한 잔 줘!", "오늘은 커피에 우유를 넣어 부드럽게 마실래!", "커피에 톡톡 터지는 탄산수를 넣어 줄래?", "한참 걸었더니 목이 말라. 시원한 아이스티 한 잔 줘!", "레몬에 탄산수를 섞어 줘! 상큼하게 기분 전환하고 싶어!" },
            new[] { "54_Gureum", "구름", "54", "3,13,12,15,16", "커피에 물 좀 넣어 줘. 오늘은 가볍게 마실래.", "아메리카노에 휘핑을 얹어 줘. 천천히 마시고 싶어.", "우유에 초콜릿을 섞어 줘. 가끔은 달콤한 것도 좋더라.", "홍차에 우유를 넣어 줘. 향은 은은하게 남았으면 좋겠어.", "말차라떼에 에스프레소 한 잔 더해 줘. 쌉싸름한 맛이 좋거든." },
            new[] { "55_Neulbom", "늘봄", "55", "1,11,10,19,24", "정신이 번쩍 들게 진한 커피 한 잔 부탁해!", "오늘은 깔끔하게 톡 쏘는 탄산수 한 잔이면 충분해!", "커피에 탄산수를 더해 줘. 톡 쏘는 맛이 있어야 흥이 나지!", "레몬이랑 탄산수를 섞어서 시원하게 한 잔 줘!", "아이스티에 레몬이랑 탄산수까지! 오늘은 기분 제대로 내 보자고!" },
            new[] { "56_Monggeul", "몽글", "56", "6,4,9,15,20", "오늘은 우유만 따뜻하게 데워 줄래?", "커피에 우유를 넣어서 부드럽게 마시고 싶어.", "초록빛 말차에 우유를 섞어 줘. 보고만 있어도 기분이 좋아져.", "향긋한 홍차에 우유를 넣어 줄래?", "우유에 딸기를 넣어 줘! 분홍색 꽃처럼 예쁘겠다." },
            new[] { "57_Noeul", "노을", "57", "9,16,13,23,24", "초록색 말차에 우유를 섞어 줘! 어떤 색이 될지 보고 싶어.", "말차랑 우유에 커피까지 넣으면 어떤 맛이 날까? 한 잔 만들어 줘!", "커피에 물을 섞고, 하얀 휘핑을 위에 얹어 줄래?", "딸기랑 말차, 우유를 한 잔에 담아 봐! 색이 정말 궁금해.", "아이스티에 레몬이랑 탄산수를 섞어 줘! 상큼하고 톡톡 튀는 맛이겠지?" },
            new[] { "58_Bamtol", "밤톨", "58", "5,21,18,25,26", "우유 거품이 폭신하게 올라간 커피 한 잔! 거품이 얼마나 오래 버티는지 맞혀 볼까?", "바나나랑 우유를 섞어 줘. 머리 쓰는 날엔 달콤한 걸 마셔야지!", "아이스티에 레몬을 넣어 줘! 얼마나 상큼해질지 궁금하네.", "딸기 우유에 휘핑까지 얹어 줘! 오늘은 좀 어려운 걸로 골라 봤어.", "홍차에 우유를 섞고 위에 휘핑도 얹어 줘. 이번엔 성공할 때까지 응원할게!" },
        };

        static UObj Guest(int index)
        {
            return Asset(Root + "CustomerSO/" + Guests[index][0] + ".asset");
        }

        [Test]
        public void 손님과_음료_등록_누락_중복_검사()
        {
            Assert.AreEqual(Drinks.Length, AssetDatabase.FindAssets("t:ScriptableObject", new[] { Root + "DrinkSO" }).Length);
            Assert.AreEqual(Guests.Length, AssetDatabase.FindAssets("t:ScriptableObject", new[] { Root + "CustomerSO" }).Length);
            var manager = ComponentOf(new[] { (GameObject)Asset(CanvasPath) }, "CCustomerOrderManager");
            var list = Field(new SerializedObject(manager), "_customerCatalog");
            var entries = Enumerable.Range(0, list.arraySize).Select(i => list.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
            CollectionAssert.AreEquivalent(Enumerable.Range(0, Guests.Length).Select(Guest).ToArray(), entries);
        }

        public static IEnumerable 주문목록()
        {
            int tc = 255;
            for (int i = 0; i < Guests.Length; i++)
            {
                string[] ids = Guests[i][3].Split(',');
                for (int j = 0; j < ids.Length; j++)
                {
                    int id = int.Parse(ids[j]);
                    yield return new TestCaseData(i, j, id)
                        .SetName("TC_" + tc++ + "_" + Guests[i][1] + "_" + Drinks[id][1] + "_주문");
                }
            }
        }

        [TestCaseSource(nameof(주문목록))]
        public void 주문검사(int i, int j, int id)
        {
            var guest = Guest(i);
            var row = Guests[i];
            Assert.AreEqual(row[1], Prop(guest, "CustomerName"));
            Assert.AreEqual(int.Parse(row[2]), Prop(guest, "CustomerID"));
            Assert.AreEqual(row.Length > 4, Prop(guest, "IsSpecialCustomer"));
            object[] orders = ((IEnumerable)Prop(guest, "Orders")).Cast<object>().ToArray();
            Assert.AreEqual(row[3].Split(',').Length, orders.Length);
            var matches = orders.Where(o => o != null && (UObj)Prop(o, "CustomerOrder") == Drink(id)).ToArray();
            Assert.AreEqual(1, matches.Length, "정답 음료 누락 또는 중복");
            string text = row.Length == 4 ? Drinks[id][1] + " 한 잔 주세요." : row[4 + j];
            Assert.AreEqual(text, Run(guest, "GetOrderSpeech", matches[0]), "주문 대사");
        }

        [TestCase(11, "piano", 15, 4, TestName = "TC_388_소담_단골조건")]
        [TestCase(12, "bookshelf", 10, 1, TestName = "TC_389_보리_단골조건")]
        [TestCase(13, "gramophone", 20, 3, TestName = "TC_390_호두_단골조건")]
        [TestCase(14, "bass-guitar", 25, 6, TestName = "TC_391_구름_단골조건")]
        [TestCase(15, "saxophone", 25, 7, TestName = "TC_392_늘봄_단골조건")]
        [TestCase(16, "flower-vase", 15, 2, TestName = "TC_393_몽글_단골조건")]
        [TestCase(17, "violin", 20, 5, TestName = "TC_394_노을_단골조건")]
        [TestCase(18, "chess-table", 30, 0, TestName = "TC_395_밤톨_단골조건")]
        public void 단골설정(int i, string furniture, int target, int unlock)
        {
            var guest = Guest(i);
            Assert.AreEqual(furniture, Prop(guest, "PreferredFurnitureId"));
            Assert.AreEqual(target, Prop(guest, "RequiredAffinity"));
            Assert.AreEqual(unlock, Convert.ToInt32(Prop(guest, "UnlockContent")));
        }

        [TestCase(0, "60,120,220", "4,5,6", TestName = "TC_243_보관대_강화")]
        [TestCase(1, "80,150,250", "4,5,6", TestName = "TC_244_손님_강화")]
        [TestCase(2, "80,140,240", "2,3,5", TestName = "TC_246_피버_강화")]
        [TestCase(3, "40,90,180", "2,4,10", TestName = "TC_245_안내선_강화")]
        [TestCase(4, "120,240,400", "10,20,30", TestName = "TC_158_186_214_판매가_강화")]
        public void 강화설정(int kind, string costs, string values)
        {
            var catalog = Asset(Root + "CafeUpgradeCatalog.asset");
            var type = catalog.GetType().GetMethod("Find").GetParameters()[0].ParameterType;
            var def = Run(catalog, "Find", Enum.ToObject(type, kind));
            Assert.IsNotNull(def);
            Assert.AreEqual(3, Prop(def, "MaxLevel"));
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(int.Parse(costs.Split(',')[i]), Run(def, "PriceForNextLevel", i));
                Assert.AreEqual(int.Parse(values.Split(',')[i]), Run(def, "ValueAtLevel", i + 1));
                if (kind == 2)
                {
                    var fever = Run(def, "FeverAtLevel", i + 1);
                    Assert.AreEqual(new float[] { 15, 20, 30 }[i], Prop(fever, "Duration"));
                    Assert.AreEqual(new float[] { 2.5f, 2f, 1.5f }[i], Prop(fever, "OrderInterval"));
                    Assert.AreEqual(new int[] { 15, 25, 50 }[i], Prop(fever, "CupSpeedBonusPercent"));
                }
            }
        }

        // 추가 EditMode 검사. 실행 중인 씬이나 저장 슬롯을 재사용하지 않는다.
        const string Extra = "MainSceneRegression";
        static Type Runtime(string name) => Type.GetType(name + ", Assembly-CSharp", true);

        static FieldInfo Member(Type type, string name)
        {
            var member = type.GetField(name, BindingFlags.Instance | BindingFlags.Static |
                BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(member, type.Name + "." + name);
            return member;
        }

        static void Set(object target, string name, object value)
        {
            var type = target.GetType();
            var property = type.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (property != null) property.SetValue(target, value);
            else Member(type, name).SetValue(target, value);
        }

        static object State(string state) => Enum.Parse(Runtime("EBusinessState"), state);
        static object Upgrade(string kind) => Enum.Parse(Runtime("ECafeUpgrade"), kind);

        static void Open(object gm)
        {
            Set(gm, "BusinessState", State("Open"));
            Set(gm, "_orderDeadline", double.PositiveInfinity);
            Set(gm, "_closeDeadline", double.PositiveInfinity);
            Set(gm, "_feverDeadline", double.NegativeInfinity);
        }

        // 비활성 오브젝트라 Awake와 Start가 실행되지 않는다. 저장 경로와 실제 슬롯은 연결하지 않는다.
        static void WithCafe(Action<MonoBehaviour> check)
        {
            Assert.IsFalse(Application.isPlaying, "EditMode에서 실행하세요.");
            var root = new GameObject("QA 임시 카페") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                root.SetActive(false);
                var gm = (MonoBehaviour)root.AddComponent(Runtime("CGameManager"));
                Set(gm, "_canSave", false);
                Set(gm, "_upgradeCatalog", Asset(Root + "CafeUpgradeCatalog.asset"));
                Set(gm, "CurrentDay", 12);
                Set(gm, "_useOpeningTutorial", true);
                Set(gm, "BusinessState", State("Closed"));
                check(gm);
            }
            finally { UObj.DestroyImmediate(root); }
        }

        static void BuyToLevel(object gm, string kind, int level)
        {
            for (int i = 0; i < level; i++)
                Assert.IsTrue((bool)Run(gm, "TryBuyUpgrade", Upgrade(kind)), kind + " 구매 " + (i + 1));
        }

        public static IEnumerable 정산목록()
        {
            for (int i = 0; i < Drinks.Length; i++)
            for (int price = 0; price <= 3; price++)
            for (int fever = 0; fever <= 3; fever++)
            {
                int tc = 131 + i + price * 28;
                yield return new TestCaseData(i, price, fever).SetName(
                    $"TC_{tc}_{Drinks[i][1]}_판매가{price}_피버{fever}_정산");
            }
        }

        [Category(Extra), TestCaseSource(nameof(정산목록))]
        public void 판매금액과_실제정산(int id, int price, int fever)
        {
            WithCafe(gm =>
            {
                BuyToLevel(gm, "DrinkPrice", price);
                BuyToLevel(gm, "Fever", fever);
                Open(gm);
                if (fever > 0) Set(gm, "_feverDeadline", double.PositiveInfinity);
                int before = (int)Prop(gm, "Balance");
                int basePrice = (int)Prop(Drink(id), "SellPrice");
                int expected = (int)Math.Ceiling(int.Parse(Drinks[id][2]) * (1m + price * 0.1m));
                int total = expected + new[] { 0, 2, 3, 5 }[fever];
                Assert.AreEqual(expected, Run(gm, "GetEffectiveSellPrice", basePrice), "팁 제외 가격");
                Run(gm, "RecordServedOrder", basePrice, id, false);
                Assert.AreEqual(before + total, Prop(gm, "Balance"), "잔액");
                Assert.AreEqual(total, Prop(gm, "DailyRevenue"), "일일 매출");
                Assert.AreEqual(1, Prop(gm, "ServedOrders"), "서빙 수");
            });
        }

        [Category(Extra)]
        [TestCase("Tray", 60, 120, 220, TestName = "TC_243_보관대_구매경계")]
        [TestCase("Customers", 80, 150, 250, TestName = "TC_244_손님_구매경계")]
        [TestCase("PathGuide", 40, 90, 180, TestName = "TC_245_안내선_구매경계")]
        [TestCase("Fever", 80, 140, 240, TestName = "TC_246_피버_구매경계")]
        [TestCase("DrinkPrice", 120, 240, 400, TestName = "TC_242_판매가_구매경계")]
        public void 강화비용과_상한(string kind, int first, int second, int third)
        {
            WithCafe(gm =>
            {
                var upgrade = Upgrade(kind);
                int level = 0;
                foreach (int cost in new[] { first, second, third })
                {
                    Set(gm, "Balance", cost - 1);
                    Assert.IsFalse((bool)Run(gm, "TryBuyUpgrade", upgrade));
                    Assert.AreEqual(cost - 1, Prop(gm, "Balance"));
                    Assert.AreEqual(level, Run(gm, "GetUpgradeLevel", upgrade));
                    Set(gm, "Balance", cost);
                    Assert.IsTrue((bool)Run(gm, "TryBuyUpgrade", upgrade));
                    Assert.AreEqual(0, Prop(gm, "Balance"));
                    Assert.AreEqual(++level, Run(gm, "GetUpgradeLevel", upgrade));
                }
                Set(gm, "Balance", 10000);
                Assert.IsFalse((bool)Run(gm, "TryBuyUpgrade", upgrade));
                Assert.AreEqual(10000, Prop(gm, "Balance"));
                Assert.AreEqual(3, Run(gm, "GetUpgradeLevel", upgrade));
            });
        }

        [Category(Extra)]
        [TestCase(1, 0.10f, 0.15f)]
        [TestCase(2, 0.125f, 0.1875f)]
        [TestCase(3, 0.15f, 0.225f)]
        public void TC_246_피버_충전과_중복발동(int level, float normal, float perfect)
        {
            WithCafe(gm =>
            {
                BuyToLevel(gm, "Fever", level);
                Open(gm);
                Assert.IsFalse((bool)Run(gm, "TryActivateFever"));
                Run(gm, "RecordServedOrder", 9, 1, false);
                Assert.AreEqual(normal, (float)Prop(gm, "FeverProgress"), 0.0001f);
                Run(gm, "RecordServedOrder", 9, 1, true);
                Assert.AreEqual(normal + perfect, (float)Prop(gm, "FeverProgress"), 0.0001f);
                for (int i = 0; i < 10; i++) Run(gm, "RecordServedOrder", 9, 1, true);
                Assert.AreEqual(1f, Prop(gm, "FeverProgress"));
                Assert.IsTrue((bool)Run(gm, "TryActivateFever"));
                Assert.IsFalse((bool)Run(gm, "TryActivateFever"));
                Run(gm, "RecordServedOrder", 9, 1, false);
                Set(gm, "_feverDeadline", double.NegativeInfinity);
                Assert.AreEqual(0f, Prop(gm, "FeverProgress"), "피버 중 재충전 금지");
                int before = (int)Prop(gm, "Balance");
                Run(gm, "RecordServedOrder", 9, 1, false);
                Assert.AreEqual(before + 9, Prop(gm, "Balance"), "종료 후 팁 미지급");
            });
        }

        [Category(Extra), Test]
        public void TC_253_정리시간과_마감후_정산()
        {
            WithCafe(gm =>
            {
                int before = (int)Prop(gm, "Balance");
                Run(gm, "RecordServedOrder", 9, 1, false);
                Assert.AreEqual(before, Prop(gm, "Balance"));
                Open(gm);
                Set(gm, "_orderDeadline", double.NegativeInfinity);
                Assert.IsTrue((bool)Prop(gm, "IsClosing"));
                Run(gm, "RecordServedOrder", 9, 1, false);
                Set(gm, "_closeDeadline", double.NegativeInfinity);
                Run(gm, "RecordServedOrder", 9, 1, false);
                Assert.AreEqual(before + 9, Prop(gm, "Balance"));
                Assert.AreEqual(9, Prop(gm, "DailyRevenue"));
                Assert.AreEqual(1, Prop(gm, "ServedOrders"));
            });
        }

        [Category(Extra)]
        [TestCase("Water", 1)]
        [TestCase("Milk", 2)]
        [TestCase("Chocolate", 6)]
        [TestCase("Matcha", 7)]
        [TestCase("SteamedMilk", 7)]
        [TestCase("SparklingWater", 8)]
        [TestCase("Tea", 8)]
        [TestCase("IcedTea", 9)]
        [TestCase("FruitJuicer", 11)]
        public void 기계_해금_전날과_당일(string name, int night)
        {
            WithCafe(gm =>
            {
                var flag = (Enum)Enum.Parse(Runtime("EMachineAvailable"), name);
                Set(gm, "CurrentDay", night - 1);
                Assert.IsFalse(((Enum)Prop(gm, "AvailableMachines")).HasFlag(flag));
                Set(gm, "CurrentDay", night);
                Assert.IsTrue(((Enum)Prop(gm, "AvailableMachines")).HasFlag(flag));
            });
        }

        static object Item(string id) => Run(Runtime("CCafeFurnitureRules"), "Find", id);

        static object Placement(string id, int x, int z, int rotation = 0)
        {
            var slot = Activator.CreateInstance(Runtime("CFurnitureSaveData"));
            Set(slot, "id", id);
            Set(slot, "placed", true);
            Set(slot, "x", x);
            Set(slot, "z", z);
            Set(slot, "rotation", rotation);
            return slot;
        }

        static IList Layout(params object[] placed)
        {
            var slots = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(Runtime("CFurnitureSaveData")));
            foreach (var slot in placed) slots.Add(slot);
            return slots;
        }

        [Category(Extra)]
        [TestCase(-29, -13, 0, true, TestName = "TC_078_허용구역_설치")]
        [TestCase(-32, -13, 0, false, TestName = "TC_080_벽밖_설치거부")]
        [TestCase(-19, 8, 0, false, TestName = "TC_079_입구_설치거부")]
        [TestCase(-20, 8, 1, false, TestName = "TC_079_입구에_대기칸_침범")]
        [TestCase(-20, 8, 0, true, TestName = "TC_079_입구에_인접한_허용칸")]
        [TestCase(-29, -13, 4, false, TestName = "TC_083_잘못된_회전거부")]
        [TestCase(-29, -13, -1, false, TestName = "TC_083_음수_회전거부")]
        public void 가구경계(int x, int z, int rotation, bool fits)
        {
            var slot = Placement("flower-vase", x, z, rotation);
            Assert.AreEqual(fits, Run(Runtime("CCafeFurnitureRules"), "Fits", Item("flower-vase"), slot, Layout()));
        }

        [Category(Extra)]
        [TestCase(0, 3, 2, -28, -11)]
        [TestCase(1, 2, 3, -27, -12)]
        [TestCase(2, 3, 2, -28, -14)]
        [TestCase(3, 2, 3, -30, -12)]
        public void TC_083_피아노_회전과_대기칸(int rotation, int w, int h, int x, int z)
        {
            var rules = Runtime("CCafeFurnitureRules");
            var piano = Item("piano");
            var slot = Placement("piano", -29, -13, rotation);
            Assert.AreEqual(new RectInt(-29, -13, w, h), Run(rules, "Footprint", piano, slot));
            Assert.AreEqual(new Vector2Int(x, z), Run(rules, "FriendCell", piano, slot));
        }

        [Category(Extra)]
        [TestCase(-29, -13, 0, false, TestName = "TC_081_가구중첩")]
        [TestCase(-28, -11, 0, false, TestName = "TC_082_손님자리_가림")]
        [TestCase(-28, -10, 2, false, TestName = "TC_082_대기칸_중복")]
        [TestCase(-30, -13, 1, false, TestName = "TC_082_대기칸이_기존가구_침범")]
        [TestCase(-26, -13, 0, true, TestName = "TC_081_바로옆_빈칸_허용")]
        public void 피아노와_꽃병(int x, int z, int rotation, bool fits)
        {
            var piano = Placement("piano", -29, -13);
            var vase = Placement("flower-vase", x, z, rotation);
            Assert.AreEqual(fits, Run(Runtime("CCafeFurnitureRules"), "Fits", Item("flower-vase"), vase, Layout(piano)));
        }

        [Category(Extra), Test]
        public void TC_077_꽃병_부족잔액과_중복구매()
        {
            WithCafe(gm =>
            {
                var vase = Item("flower-vase");
                Set(gm, "Balance", 79);
                Assert.IsFalse((bool)Run(gm, "TryBuyFurniture", vase));
                Assert.AreEqual(79, Prop(gm, "Balance"));
                Set(gm, "Balance", 160);
                Assert.IsTrue((bool)Run(gm, "TryBuyFurniture", vase));
                Assert.IsFalse((bool)Run(gm, "TryBuyFurniture", vase));
                Assert.AreEqual(80, Prop(gm, "Balance"));
                Assert.IsFalse((bool)Run(gm, "TryBuyFurniture", Item("reward-golden-cup")));
                Assert.AreEqual(1, Furniture(gm).Count);
            });
        }

        static IList Furniture(object gm) => (IList)Member(gm.GetType(), "_furniture").GetValue(gm);

        [Category(Extra), Test]
        public void TC_086_배치_저장데이터_검사()
        {
            var rules = Runtime("CCafeFurnitureRules");
            var vase = Placement("flower-vase", -29, -13);
            Assert.IsTrue((bool)Run(rules, "Validate", Layout(vase)));
            Assert.IsFalse((bool)Run(rules, "Validate", Layout(vase, Placement("flower-vase", -26, -13))));
            Assert.IsFalse((bool)Run(rules, "Validate", Layout(vase, Placement("piano", -29, -13))));
            Assert.IsFalse((bool)Run(rules, "Validate", Layout(Placement("missing", -29, -13))));
            // 구버전 입구 가구는 세이브 자체를 거부하지 않고 불러올 때 회수한다.
            var old = Placement("flower-vase", -19, 8);
            Assert.IsTrue((bool)Run(rules, "Validate", Layout(old)));
            Assert.IsTrue((bool)Run(rules, "BlocksEntrance", Item("flower-vase"), old));
        }

        // 친구 기록은 기존 객체를 별도로 보관한다. 저장 파일과 실행 중인 매니저는 사용하지 않는다.
        static void WithFriends(Action<MonoBehaviour, Type> check)
        {
            WithCafe(gm =>
            {
                var store = Runtime("CCustomerProgressStore");
                var instance = gm.GetType().GetProperty("Instance");
                var original = instance.GetValue(null);
                Assert.IsNull(original, "실행 중인 카페가 있어 테스트를 중단합니다.");
                var progress = (IDictionary)Member(store, "ProgressByCustomerId").GetValue(null);
                var previous = new List<DictionaryEntry>();
                foreach (DictionaryEntry pair in progress) previous.Add(pair);
                try
                {
                    progress.Clear();
                    instance.SetValue(null, gm);
                    check(gm, store);
                }
                finally
                {
                    instance.SetValue(null, original);
                    progress.Clear();
                    foreach (var pair in previous) progress.Add(pair.Key, pair.Value);
                }
            });
        }

        [Category(Extra)]
        [TestCase(11, "piano", 15, TestName = "TC_388_소담_서빙과_단골")]
        [TestCase(12, "bookshelf", 10, TestName = "TC_389_보리_서빙과_단골")]
        [TestCase(13, "gramophone", 20, TestName = "TC_390_호두_서빙과_단골")]
        [TestCase(14, "bass-guitar", 25, TestName = "TC_391_구름_서빙과_단골")]
        [TestCase(15, "saxophone", 25, TestName = "TC_392_늘봄_서빙과_단골")]
        [TestCase(16, "flower-vase", 15, TestName = "TC_393_몽글_서빙과_단골")]
        [TestCase(17, "violin", 20, TestName = "TC_394_노을_서빙과_단골")]
        [TestCase(18, "chess-table", 30, TestName = "TC_395_밤톨_서빙과_단골")]
        public void 특별손님_방문(int index, string furniture, int maximum)
        {
            WithFriends((gm, store) =>
            {
                var guest = Guest(index);
                var customer = gm.gameObject.AddComponent(Runtime("CCustomer"));
                Run(customer, "Initialize", guest);
                int id = (int)Prop(guest, "CustomerID");
                int drinkId = int.Parse(Guests[index][3].Split(',')[0]);
                var drink = Drink(drinkId);
                var wrong = Drink((drinkId + 1) % Drinks.Length);
                int orderIndex = Array.FindIndex(((IEnumerable)Prop(guest, "Orders")).Cast<object>().ToArray(),
                    o => (UObj)Prop(o, "CustomerOrder") == drink);
                Assert.IsTrue((bool)Run(gm, "TryBuyFurniture", Item(furniture)));
                Assert.IsTrue((bool)Run(customer, "TryStartOrder", orderIndex));
                Assert.IsFalse((bool)Run(customer, "TryStartOrder", orderIndex));
                Assert.IsFalse((bool)Run(customer, "TryServe", wrong));
                Assert.AreEqual(0d, Prop(customer, "Affinity"));
                Assert.AreEqual(0, Run(store, "GetServedCount", id, drinkId));
                Assert.IsTrue((bool)Run(customer, "TryServe", drink));
                Assert.IsFalse((bool)Run(customer, "TryServe", drink), "동일 주문 중복 지급");
                Assert.AreEqual(1d, Prop(customer, "Affinity"), "구매만 한 상태");
                Assert.AreEqual(1, Run(store, "GetServedCount", id, drinkId));

                Assert.IsTrue((bool)Run(gm, "TryPlaceFurniture", Item(furniture), Placement(furniture, -29, -13)));
                for (int n = 1; n <= maximum / 2.5 + 1; n++)
                {
                    Assert.IsTrue((bool)Run(customer, "TryStartOrder", orderIndex));
                    Assert.IsTrue((bool)Run(customer, "TryServe", drink));
                    double expected = Math.Min(maximum, 1 + 2.5 * n);
                    Assert.AreEqual(expected, Prop(customer, "Affinity"));
                    Assert.AreEqual(expected == maximum, Run(store, "IsRegular", id));
                    Assert.AreEqual(n + 1, Run(store, "GetServedCount", id, drinkId));
                    if (n == 1)
                    {
                        var saved = Run(store, "Capture");
                        Run(store, "ClearSession");
                        Run(store, "Restore", saved);
                        Assert.AreEqual(3.5d, Prop(customer, "Affinity"), "반 칸 복원");
                    }
                }
                var unlock = Prop(guest, "UnlockContent");
                Assert.IsFalse((bool)Run(gm, "IsFriendContentUnlocked", unlock));
                Run(store, "CompleteDialogue", id, Enum.Parse(Runtime("EGuestDialogueCompletion"), "RegularFirst"));
                bool hasContent = index != 18;
                Assert.AreEqual(hasContent, Run(gm, "IsFriendContentUnlocked", unlock));
                Set(Run(gm, "FindFurniture", furniture), "placed", false);
                Run(gm, "RefreshFriendContentUnlocks", false);
                Assert.AreEqual(hasContent, Run(gm, "IsFriendContentUnlocked", unlock), "회수 후 해금 상태");
            });
        }

        [Category(Extra), Test]
        public void TC_086_구버전_입구가구만_보관함으로_회수()
        {
            WithFriends((gm, store) =>
            {
                var type = Runtime("CSaveData");
                var save = Activator.CreateInstance(type);
                Set(save, "completedDays", 12);
                Set(save, "upgrades", Activator.CreateInstance(Member(type, "upgrades").FieldType));
                Set(save, "customers", Run(store, "Capture"));
                Set(save, "furniture", Layout(Placement("flower-vase", -19, 8), Placement("piano", -29, -13)));
                Run(gm, "ApplyCheckpoint", save, null, null);
                Assert.AreEqual(2, Furniture(gm).Count);
                var placed = Member(Runtime("CFurnitureSaveData"), "placed");
                Assert.AreEqual(false, placed.GetValue(Run(gm, "FindFurniture", "flower-vase")));
                Assert.AreEqual(true, placed.GetValue(Run(gm, "FindFurniture", "piano")));
            });
        }

        static void Stamp(object book, int tab, int index, bool expected)
        {
            Assert.AreEqual(expected, Run(book, "IsComplete", tab, index),
                $"도장판 탭 {tab + 1}, 도장 {index + 1}");
        }

        static void RewardOnce(object gm, int tab, string reward)
        {
            var book = Prop(gm, "Achievements");
            Assert.AreEqual(6, Run(book, "CompletedCount", tab));
            Assert.IsNull(Run(gm, "FindFurniture", reward));
            Run(gm, "GrantAchievementRewards");
            var first = Run(gm, "FindFurniture", reward);
            Assert.IsNotNull(first);
            Run(gm, "GrantAchievementRewards");
            Assert.AreSame(first, Run(gm, "FindFurniture", reward));
            var id = Member(Runtime("CFurnitureSaveData"), "id");
            Assert.AreEqual(1, Furniture(gm).Cast<object>().Count(f => (string)id.GetValue(f) == reward));
        }

        [Category(Extra), Test]
        public void TC_406_411_제조_도장과_황금커피잔()
        {
            WithCafe(gm =>
            {
                var book = Prop(gm, "Achievements");
                var espresso = Drink(1);
                for (int n = 1; n <= 21; n++)
                {
                    Run(book, "RecordManufacture", espresso, 1, true);
                    Stamp(book, 0, 0, true);
                    Stamp(book, 0, 1, n >= 20);
                }
                Assert.AreEqual(1L, Run(book, "Progress", 0, 4), "같은 음료의 중복 집계");
                Run(book, "RecordManufacture", espresso, 2, true);
                Stamp(book, 0, 2, false);
                Run(book, "RecordManufacture", espresso, 3, true);
                Stamp(book, 0, 2, true);
                var cream = Drink(8);
                for (int n = 1; n <= 11; n++)
                {
                    Run(book, "RecordManufacture", cream, 1, false);
                    Stamp(book, 0, 3, n >= 10);
                }
                Assert.AreEqual(21L, Run(book, "Progress", 0, 1), "토핑으로 최소 반사 재집계 금지");
                int unique = 2;
                for (int id = 0; id < 27; id++)
                {
                    if (id == 1 || id == 8) continue;
                    Run(book, "RecordManufacture", Drink(id), 3, true);
                    unique++;
                    Stamp(book, 0, 4, unique >= 10);
                    Stamp(book, 0, 5, unique == 27);
                }
                RewardOnce(gm, 0, "reward-golden-cup");
            });
        }

        [Category(Extra), Test]
        public void TC_412_417_영업_도장과_명예의간판()
        {
            WithCafe(gm =>
            {
                var book = Prop(gm, "Achievements");
                Stamp(book, 1, 0, false);
                for (int n = 1; n <= 50; n++)
                {
                    Run(book, "RecordServe", n == 50 ? 19 : 20, Math.Min(10, n));
                    Stamp(book, 1, 0, true);
                    Stamp(book, 1, 1, n >= 10);
                    Stamp(book, 1, 3, n >= 50);
                }
                Assert.AreEqual(999L, Run(book, "Progress", 1, 4));
                Stamp(book, 1, 4, false);
                Run(book, "RecordServe", 1, 1);
                Stamp(book, 1, 4, true);
                Assert.AreEqual(1000L, Run(book, "Progress", 1, 4));
                Stamp(book, 1, 2, false);
                Run(book, "RecordFever");
                Stamp(book, 1, 2, true);
                Run(book, "RecordDay", 9);
                Stamp(book, 1, 5, false);
                Run(book, "RecordDay", 10);
                Stamp(book, 1, 5, true);
                RewardOnce(gm, 1, "reward-honor-sign");
            });
        }

        [Category(Extra), Test]
        public void TC_418_423_추억_도장과_기념사진()
        {
            WithFriends((gm, store) =>
            {
                var book = Prop(gm, "Achievements");
                Assert.AreEqual(0, Run(book, "CompletedCount", 2));
                Run(book, "RecordTalk");
                Run(book, "RecordFurniture");
                Stamp(book, 2, 0, true);
                Stamp(book, 2, 1, true);
                for (int i = 11; i <= 18; i++)
                {
                    var guest = Guest(i);
                    int id = (int)Prop(guest, "CustomerID");
                    int target = (int)Prop(guest, "RequiredAffinity");
                    int favorite = int.Parse(Guests[i][3].Split(',')[0]);
                    Run(store, "RecordServedDrink", id, favorite);
                    Run(store, "RecordServedDrink", id, favorite);
                    Run(store, "IncreaseAffinity", id, (double)target, target);
                    Run(book, "RefreshFriends");
                    Assert.AreEqual((long)i - 10, Run(book, "Progress", 2, 3));
                    Stamp(book, 2, 2, true);
                    Stamp(book, 2, 3, i == 18);
                    Stamp(book, 2, 5, i == 18);
                }
                Stamp(book, 2, 4, false);
                Run(book, "RecordEnsemble");
                Stamp(book, 2, 4, true);
                RewardOnce(gm, 2, "reward-friend-photo");
            });
        }

    }
}
#endif
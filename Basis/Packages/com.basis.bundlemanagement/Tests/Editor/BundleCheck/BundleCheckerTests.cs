#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;

namespace Basis.BundleCheck.Tests
{
    public sealed class BundleCheckerTests
    {
        private const string Allowed = "Shop.Door", Unlisted = "Shop.Drill";
        private const long Root = 1, Child = 2;

        private static BundleCheckPolicy Policy()
        {
            BundleCheckPolicy policy = new BundleCheckPolicy(new[] { Allowed, "UnityEngine.Transform", "UnityEngine.Animator", "UnityEngine.Camera", "UnityEngine.AudioSource", "UnityEngine.Application" });
            policy.AssetScripts.Add("Shop.Settings");
            policy.ManagedReferences.Add("Shop.Step");
            return policy;
        }

        private static BundleCheckResult Check(TestFile file, BundleCheckPolicy policy = null, int archive = 9)
        {
            byte[] bundle = TestBundle.Pack(file, archive);
            BundleCheckResult result = BundleChecker.Check(bundle, TestBundle.CrcOf(bundle), policy ?? Policy());
            if (result.Verdict != BundleVerdict.Refused)
            {
                Expect.Equal(TestBundle.CrcOf(result.Bytes), result.Crc, "checksum");
            }
            return result;
        }

        private static void Refused(BundleCheckResult result)
        {
            Expect.Equal(BundleVerdict.Refused, result.Verdict, result.Summary());
            Expect.True(result.Bytes == null && result.Reason != null, "no bytes, but a reason");
        }

        private static byte[] Expected(Values values) => values.ToArray();

        private static void Same(byte[] expected, byte[] actual, string what) => Expect.True(actual != null && expected.AsSpan().SequenceEqual(actual), what);

        private static TestFile File(int format = 26) => new TestFile(TestBundle.Id) { Format = format };

        // ---- components, scripts and assets

        [Test]
        public void Removes_UnlistedScripts()
        {
            foreach (int format in new[] { 22, 23, 26 })
            {
                TestFile file = File(format);
                TestFile.TypeEntry door = file.AddScript(Allowed, Field.Int("width")), drill = file.AddScript(Unlisted, Field.Int("speed"));
                long kept = file.Add(door, file.ScriptHead(door, Root).Int(5)), removed = file.Add(drill, file.ScriptHead(drill, Root).Int(6)), transform = file.AddComponent(4, Root);
                file.AddGameObject(Root, transform, removed, kept);
                BundleCheckResult result = Check(file);
                Expect.Equal(BundleVerdict.Rewritten, result.Verdict, result.Summary());
                Expect.Equal(1, result[BundleFinding.ComponentRemoved]);
                using Reading reading = new Reading(result.Bytes);
                Expect.True(!reading.Has(removed) && reading.Has(kept) && reading.Has(transform), "only the unlisted one is gone");
                Same(Expected(new Values().Int(2).Pointer(transform).Pointer(kept).Int(3).Text("thing")), reading.Object(Root), "the owner lists what is left");
                Same(Expected(file.ScriptHead(door, Root).Int(5)), reading.Object(kept), "the allowed one is as it was");
            }
        }

        [Test]
        public void Removes_UnlistedEngineComponents()
        {
            TestFile file = File();
            long transform = file.AddComponent(4, Root), listener = file.AddComponent(81, Root), camera = file.AddComponent(20, Root);
            file.AddGameObject(Root, transform, listener, camera);
            BundleCheckResult result = Check(file);
            Expect.Equal(1, result[BundleFinding.ComponentRemoved]);
            Expect.True(result.TypeNames.Contains("ComponentRemoved: UnityEngine.AudioListener"), "named in the result");
            using Reading reading = new Reading(result.Bytes);
            Expect.True(!reading.Has(listener) && reading.Has(camera), "only the unlisted one is gone");
        }

        [Test]
        public void Removes_ScriptsTheClientDoesNotHave()
        {
            TestFile file = File();
            TestFile.TypeEntry door = file.AddScript(Allowed);
            long script = file.Add(door, file.ScriptHead(door, Root));
            file.AddGameObject(Root, file.AddComponent(4, Root), script);
            BundleCheckPolicy policy = Policy();
            policy.ClientHasScript = (name, assembly) => name != Allowed && assembly == "Assembly-CSharp";
            BundleCheckResult result = Check(file, policy);
            Expect.Equal(1, result[BundleFinding.MissingScriptRemoved]);
            using Reading reading = new Reading(result.Bytes);
            Expect.True(!reading.Has(script), "gone");
        }

        [Test]
        public void Removes_ScriptsWithoutAScriptObject()
        {
            TestFile file = File();
            TestFile.TypeEntry door = file.AddScript(Allowed);
            long orphan = file.Add(door, new Values().Pointer(Root).Bool(true).Pointer(12345).Text(string.Empty)), kept = file.Add(door, file.ScriptHead(door, Root));
            file.AddGameObject(Root, orphan, kept);
            BundleCheckResult result = Check(file);
            Expect.Equal(1, result[BundleFinding.MissingScriptRemoved]);
            using Reading reading = new Reading(result.Bytes);
            Expect.True(!reading.Has(orphan) && reading.Has(kept), "only the one without a script is gone");
        }

        [Test]
        public void Removes_UnlistedAssetScripts_OrReportsThem()
        {
            TestFile file = File();
            TestFile.TypeEntry settings = file.AddScript("Shop.Settings", Field.Int("n")), other = file.AddScript("Shop.Ledger", Field.Int("n"));
            long kept = file.Add(settings, file.ScriptHead(settings, 0).Int(1)), removed = file.Add(other, file.ScriptHead(other, 0).Int(1));
            file.AddGameObject(Root, file.AddComponent(4, Root));
            BundleCheckResult result = Check(file);
            Expect.Equal(1, result[BundleFinding.AssetScriptRemoved]);
            using (Reading reading = new Reading(result.Bytes))
            {
                Expect.True(reading.Has(kept) && !reading.Has(removed), "only the unlisted one is gone");
            }
            BundleCheckPolicy policy = Policy();
            policy.UnlistedAssetScripts = CheckMode.Report;
            policy.NewFileNames = false;
            result = Check(file, policy);
            Expect.Equal(BundleVerdict.Clean, result.Verdict);
            Expect.Equal(1, result[BundleFinding.AssetScriptReported]);
        }

        [Test]
        public void Reports_AScriptUnderAnotherName()
        {
            foreach (int format in new[] { 23, 26 })
            {
                TestFile file = File(format);
                TestFile.TypeEntry drill = file.AddScript(Unlisted, Field.Int("speed"));
                file.AddGameObject(Root, file.Add(drill, file.ScriptHead(drill, Root).Int(1)));
                // The script object names the allowed class, the type still carries the hash of the other one.
                file.Objects[0].Data = new Values().Text("Door").Int(0).Text("Door").Text("Shop").Text("Assembly-CSharp").ToArray();
                // The engine goes by the script object, so that name is held against the list and the hash is only counted.
                BundleCheckResult result = Check(file);
                Expect.True(result[BundleFinding.LayoutHashReported] == 1 && result[BundleFinding.LayoutHashCorrected] == 1 && result[BundleFinding.ComponentRemoved] == 0, result.Summary());
                TestFile named = File(format);
                TestFile.TypeEntry door = named.AddScript(Allowed, Field.Int("speed"));
                door.LayoutHash = new byte[16];
                named.AddGameObject(Root, named.Add(door, named.ScriptHead(door, Root).Int(1)));
                result = Check(named);
                Expect.True(result.Verdict != BundleVerdict.Refused && result[BundleFinding.LayoutHashCorrected] == 1, result.Summary());
            }
        }

        [Test]
        public void Removes_AnObjectWhoseTypeBelongsToAnotherScript()
        {
            TestFile file = File();
            TestFile.TypeEntry door = file.AddScript(Allowed, Field.Int("n")), drill = file.AddScript(Unlisted, Field.Int("n"));
            long mixed = file.Add(door, new Values().Pointer(Root).Bool(true).Pointer(file.ScriptObject(drill)).Text(string.Empty).Int(1));
            file.AddGameObject(Root, file.AddComponent(4, Root), mixed);
            using Reading reading = new Reading(Check(file).Bytes);
            Expect.True(!reading.Has(mixed), "gone");
        }

        [Test]
        public void Corrects_HashesOfTheOldestFormat()
        {
            TestFile file = File(22);
            TestFile.TypeEntry door = file.AddScript(Allowed, Field.Int("n"));
            door.LayoutHash = new byte[16];
            file.AddGameObject(Root, file.Add(door, file.ScriptHead(door, Root).Int(1)));
            BundleCheckResult result = Check(file);
            Expect.True(result.Verdict != BundleVerdict.Refused && result[BundleFinding.LayoutHashCorrected] == 1, result.Summary());
        }

        [Test]
        public void Keeps_ConvertedComponents()
        {
            TestFile file = File();
            long listener = file.AddComponent(81, Root);
            file.AddGameObject(Root, listener);
            BundleCheckPolicy policy = Policy();
            policy.ConvertedComponents.Add("UnityEngine.AudioListener");
            using Reading reading = new Reading(Check(file, policy).Bytes);
            Expect.True(reading.Has(listener), "kept for the caller to replace");
        }

        [Test]
        public void Removes_UnknownComponentsAndProjectManagers()
        {
            TestFile file = File();
            long unknown = file.Add(file.Type(987654, new Field("Thing", "Base", -1, Field.Int("n"))), new Values().Int(1)), component = file.Add(file.Type(987655, new Field("Part", "Base", -1, Field.Pointer("m_GameObject"))), new Values().Pointer(Root)), manager = file.Add(file.Type(5, new Field("TimeManager", "Base", -1, Field.Int("n"))), new Values().Int(1));
            file.AddGameObject(Root, file.AddComponent(4, Root));
            BundleCheckResult result = Check(file);
            Expect.Equal(2, result[BundleFinding.UnknownObjectRemoved], result.Summary());
            using Reading reading = new Reading(result.Bytes);
            Expect.True(!reading.Has(component) && !reading.Has(manager) && reading.Has(Root), "gone");
            Expect.True(reading.Has(unknown) && result[BundleFinding.UnknownObjectReported] == 1, "an asset of a class of another version stays");
        }

        [Test]
        public void Corrects_HashesThatAreNotThoseOfTheirType()
        {
            TestFile file = File();
            TestFile.TypeEntry clip = file.Type(74, new Field("AnimationClip", "Base", -1, Field.Text("m_Name")));
            clip.LayoutHash = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 };
            file.Add(clip, new Values().Text("clip"));
            file.AddGameObject(Root, file.AddComponent(4, Root));
            BundleCheckResult result = Check(file);
            Expect.True(result.Verdict != BundleVerdict.Refused && result[BundleFinding.LayoutHashCorrected] == 1, result.Summary());
        }

        [Test]
        public void Removes_ComponentsThatDoNotNameTheirObject()
        {
            BundleCheckPolicy policy = Policy();
            policy.UnlistedAssetScripts = CheckMode.Report;
            TestFile file = File();
            TestFile.TypeEntry drill = file.AddScript(Unlisted);
            long loose = file.Add(drill, file.ScriptHead(drill, 0)), foreign = file.AddComponent(20, Child), own = file.AddComponent(20, Root);
            file.AddGameObject(Root, own, loose, foreign);
            file.AddGameObject(Child, foreign);
            BundleCheckResult result = Check(file, policy);
            Expect.Equal(2, result[BundleFinding.UnattachedComponentRemoved], result.Summary());
            using Reading reading = new Reading(result.Bytes);
            Same(Expected(new Values().Int(1).Pointer(own).Int(3).Text("thing")), reading.Object(Root), "only its own component is listed");
            Same(Expected(new Values().Int(1).Pointer(foreign).Int(3).Text("thing")), reading.Object(Child), "the other object keeps its own");
        }

        [Test]
        public void Refuses_AScriptObjectThatNamesItsClassTwice()
        {
            TestFile file = File();
            file.Type(115, new Field("MonoScript", "Base", -1, Field.Text("m_Name"), Field.Int("m_ExecutionOrder"), Field.Text("m_ClassName"), Field.Text("m_Namespace"), Field.Text("m_AssemblyName"), Field.Text("m_ClassName")));
            TestFile.TypeEntry door = file.AddScript(Allowed);
            file.Objects[0].Data = new Values().Text("Door").Int(0).Text("Drill").Text("Shop").Text("Assembly-CSharp").Text("Door").ToArray();
            file.AddGameObject(Root, file.Add(door, file.ScriptHead(door, Root)));
            Refused(Check(file));
        }

        [Test]
        public void Refuses_ObjectFilesNamedAsData()
        {
            TestFile file = File();
            file.AddGameObject(Root, file.AddComponent(4, Root));
            byte[] bundle = TestBundle.Pack(9, true, false, (file.Name, file.Build()), (TestBundle.Id + ".resS", file.Build()));
            Refused(BundleChecker.Check(bundle, 0, Policy()));
            Refused(BundleChecker.Check(TestBundle.Pack(9, true, false, true, (file.Name, file.Build()), (TestBundle.Id + ".resS", file.Build())), 0, Policy()));
        }

        [Test]
        public void Refuses_TypesThatKeepTheWalkBusy()
        {
            Field[] empty = new Field[20000];
            for (int index = 0; index < empty.Length; index++)
            {
                empty[index] = new Field("Nothing", "n", 0);
            }
            TestFile file = File();
            Field[] inner = empty.Append(Field.List("list", Field.Int("data"))).ToArray();
            TestFile.TypeEntry door = file.AddScript(Allowed, Field.Event("opened"), Field.List("many", new Field("Holder", "data", -1, inner)));
            Values data = file.ScriptHead(door, Root).Int(0).Int(100000);
            data.Raw(new byte[400000]);
            file.AddGameObject(Root, file.Add(door, data));
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            Refused(Check(file));
            Expect.True(watch.Elapsed.TotalSeconds < 10, "ends soon: " + watch.Elapsed);
        }

        [Test]
        public void ManyFilesAndReferences_EndSoon()
        {
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            TestFile file = File();
            for (int index = 0; index < 250000; index++)
            {
                file.References.Add("a");
            }
            file.AddGameObject(Root, file.AddComponent(4, Root));
            Refused(Check(file));
            file.References.RemoveRange(20000, 230000);
            byte[] main = file.Build(), other = File().Build();
            (string, byte[])[] files = Enumerable.Range(0, 3000).Select(index => (index == 0 ? file.Name : "f" + index, index == 0 ? main : other)).ToArray();
            BundleCheckResult result = BundleChecker.Check(TestBundle.Pack(9, true, false, files), 0, Policy());
            Expect.Equal(20000, result[BundleFinding.FileReferenceCut], result.Summary());
            // One long name, used by every field of many types.
            Field[] fields = new Field[30000];
            string name = new string('n', 60);
            for (int index = 0; index < fields.Length; index++)
            {
                fields[index] = new Field("int", index % 2 == 0 ? name : name + "m", 4);
            }
            file = File();
            for (int index = 0; index < 60; index++)
            {
                file.Type(21, new Field("Material", "Base", -1, fields));
            }
            file.AddGameObject(Root, file.AddComponent(4, Root));
            Refused(Check(file));
            Expect.True(watch.Elapsed.TotalSeconds < 20, "ends soon: " + watch.Elapsed);
        }

        // ---- events

        private static (BundleCheckResult Result, int Calls, byte[] Data) RunCalls(BundleCheckPolicy policy, Func<TestFile, long, Values, Values> calls, Action<TestFile> prepare = null)
        {
            TestFile file = File();
            TestFile.TypeEntry door = file.AddScript(Allowed, Field.Event("opened"), Field.Int("after"));
            long id = file.NewId();
            prepare?.Invoke(file);
            file.Add(door, calls(file, id, file.ScriptHead(door, Root)).Int(77), id);
            file.AddGameObject(Root, file.AddComponent(4, Root, "Transform"), id);
            BundleCheckResult result = Check(file, policy);
            if (result.Verdict == BundleVerdict.Refused)
            {
                return (result, -1, null);
            }
            using Reading reading = new Reading(result.Bytes);
            byte[] data = reading.Object(id);
            int countAt = file.ScriptHead(door, Root).Length;
            Expect.Equal(77, BitConverter.ToInt32(data, data.Length - 4), "what follows the event is untouched");
            return (result, BitConverter.ToInt32(data, countAt), data);
        }

        [Test]
        public void Removes_BlockedEventCalls()
        {
            foreach (string method in new[] { "OpenURL", "LoadScene", "Quit", "WriteAllText", "" })
            {
                (BundleCheckResult result, int calls, byte[] data) = RunCalls(null, (file, door, head) => head.Int(3).Call(door, "Close").Call(door, method, "argument").Call(door, "Lock"));
                Expect.Equal(2, calls, method);
                Expect.Equal(1, result[BundleFinding.EventCallRemoved]);
                Expect.True(data.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes("argument")) < 0, "nothing of the call is left");
            }
        }

        [Test]
        public void Keeps_AllowedEventCalls()
        {
            BundleCheckPolicy policy = Policy();
            policy.NewFileNames = false;
            (BundleCheckResult result, int calls, byte[] _) = RunCalls(policy, (file, door, head) => head.Int(2).Call(door, "Close", "https://example.org/a").Call(door, "Lock"));
            Expect.Equal(BundleVerdict.Clean, result.Verdict, result.Summary());
            Expect.Equal(2, calls);
        }

        [Test]
        public void Removes_EventCallsWithoutATarget()
        {
            Expect.Equal(0, RunCalls(null, (file, door, head) => head.Int(1).Call(0, "Close")).Calls);
        }

        [Test]
        public void Removes_EventCallsToUnlistedAndBlockedTargets()
        {
            long drillId = 0, material = 0;
            (BundleCheckResult result, int calls, byte[] _) = RunCalls(null, (file, door, head) => head.Int(4).Call(drillId, "Start").Call(door, "Close").Call(material, "SetColor").Call(Root, "SetActive"), file =>
            {
                TestFile.TypeEntry drill = file.AddScript(Unlisted);
                drillId = file.Add(drill, file.ScriptHead(drill, Root));
                material = file.Add(file.Type(21, new Field("Material", "Base", -1, Field.Text("m_Name"))), new Values().Text("m"));
            });
            Expect.Equal(1, calls, result.Summary());
            Expect.Equal(3, result[BundleFinding.EventCallRemoved]);
        }

        [Test]
        public void Blocklists_WinOverTheAllowlist()
        {
            BundleCheckPolicy policy = Policy();
            policy.BlockedTargets.Add(Allowed);
            Expect.Equal(0, RunCalls(policy, (file, door, head) => head.Int(1).Call(door, "Close")).Calls);
            policy = Policy();
            policy.BlockedTargetPrefixes.Add("Shop.");
            Expect.Equal(0, RunCalls(policy, (file, door, head) => head.Int(1).Call(door, "Close")).Calls);
        }

        [Test]
        public void Removes_EventCallsToObjectsOfOtherFiles()
        {
            BundleCheckPolicy policy = Policy();
            Expect.Equal(0, RunCalls(policy, (file, door, head) => head.Int(1).Call(5, "Close", file: 1), file => file.References.Add("Library/unity default resources")).Calls);
        }

        [Test]
        public void EventCallsInAssets_KeepUnlistedTargetsWhenAsked()
        {
            TestFile file = File();
            TestFile.TypeEntry settings = file.AddScript("Shop.Settings", Field.Event("changed"));
            long id = file.Add(settings, file.ScriptHead(settings, 0).Int(3).Call(Root, "SetActive").Call(0, "Close").Call(Root, "SendMessage", "Close"));
            file.AddGameObject(Root, file.AddComponent(4, Root));
            Expect.Equal(3, Check(file)[BundleFinding.EventCallRemoved]);
            BundleCheckPolicy policy = Policy();
            policy.UnlistedEventTargets = CheckMode.Report;
            BundleCheckResult result = Check(file, policy);
            Expect.True(result[BundleFinding.EventCallReported] == 2 && result[BundleFinding.EventCallRemoved] == 1, result.Summary());
            using Reading reading = new Reading(result.Bytes);
            Same(Expected(file.ScriptHead(settings, 0).Int(2).Call(Root, "SetActive").Call(Root, "SendMessage", "Close")), reading.Object(id), "the harmless calls stay");
        }

        [Test]
        public void MethodsByName_AreJudgedByTheNameTheyCall()
        {
            foreach ((string method, string argument, bool kept) in new[] { ("SendMessage", "Close", true), ("StartCoroutine", "Swing", true), ("SendMessage", "OpenURL", false), ("BroadcastMessage", "Quit", false), ("SendMessage", "OpenPreparedUrl", false), ("SendMessage", "<Close>b__0", false), ("OpenPreparedUrl", "a", false), ("<Close>b__0", "a", false) })
            {
                Expect.Equal(kept ? 1 : 0, RunCalls(null, (file, door, head) => head.Int(1).Call(door, method, argument)).Calls, method + " " + argument);
            }
            long transform = 0;
            Expect.Equal(1, RunCalls(null, (file, door, head) => head.Int(1).Call(transform, "SendMessage", "Close"), file => transform = file.AddComponent(4, Root)).Calls, "on an engine component too");
            Expect.Equal(0, RunCalls(null, (file, door, head) => head.Int(1).Call(transform, "SendMessageUpwards", "OpenURL"), file => transform = file.AddComponent(4, Root)).Calls, "but not for a blocked name");
        }

        [Test]
        public void EventTexts_LoseOutsidePathsAndForeignTypeNames()
        {
            foreach ((string method, string argument, bool cut) in new[] { ("set_url", "C:/none/a.mp4", true), ("LoadFromPath", "//no-such-host/none/a", true), ("set_url", "https://example.org/a.mp4", false), ("set_text", "/// EYES ///", false), ("set_text", "a:b", false) })
            {
                (BundleCheckResult result, int calls, byte[] data) = RunCalls(null, (file, door, head) => head.Int(1).Call(door, method, argument));
                Expect.True(calls == 1 && result[BundleFinding.EventTextCut] == (cut ? 1 : 0), method + " " + argument);
                Expect.True(data.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(argument)) < 0 == cut, argument);
            }
            foreach ((string type, bool cut) in new[] { ("", false), ("Shop.Door, Assembly-CSharp", false), ("UnityEngine.Behaviour, UnityEngine", false), ("System.Example, mscorlib", true) })
            {
                (BundleCheckResult result, int calls, byte[] data) = RunCalls(null, (file, door, head) => head.Int(1).Call(door, "Close", type: type));
                Expect.True(calls == 1 && result[BundleFinding.EventTargetNameCleared] == (cut ? 1 : 0), type);
                Expect.True(data.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes("Example")) < 0, type);
            }
        }

        [Test]
        public void EventCallsInDeeplyNestedData_FollowThePolicy()
        {
            BundleCheckPolicy policy = Policy();
            policy.UnlistedEventTargets = CheckMode.Report;
            for (int depth = 0; depth <= 9; depth++)
            {
                Field field = Field.Event("deep");
                for (int level = 0; level < depth; level++)
                {
                    field = level % 2 == 0 ? new Field("Holder", "holder" + level, -1, field) : Field.List("list" + level, new Field("Holder", "data", -1, field));
                }
                TestFile file = File();
                TestFile.TypeEntry door = file.AddScript(Allowed, field);
                Values data = file.ScriptHead(door, Root);
                for (int level = depth - 1; level >= 0; level--)
                {
                    if (level % 2 == 1)
                    {
                        data.Int(1);
                    }
                }
                file.AddGameObject(Root, file.Add(door, data.Int(1).Call(Root, "SetActive")));
                BundleCheckResult result = Check(file, policy);
                Expect.Equal(1, result[BundleFinding.EventCallReported], "depth " + depth);
                Expect.Equal(1, Check(file)[BundleFinding.EventCallRemoved], "depth " + depth);
            }
        }

        private static Field CallElement(params Field[] fields) => new Field("PersistentCall", "data", -1, fields);
        private static Field Group(string group, string list, Field element) => new Field("UnityEvent", "opened", -1, new Field("PersistentCallGroup", group, -1, Field.List(list, element)));
        private static Field Arguments(string name, params Field[] texts) => new Field("ArgumentCache", name, -1, texts);

        // One script object with these fields; what it stores after its head is given and what must be left of it.
        private static BundleCheckResult CheckEvents(Field shape, Func<Values, long, Values> values, Func<Values, long, Values> left)
        {
            TestFile file = File();
            TestFile.TypeEntry door = file.AddScript(Allowed, shape, Field.Int("after"));
            long id = file.NewId();
            file.Add(door, values(file.ScriptHead(door, Root), id).Int(77), id);
            file.AddGameObject(Root, id);
            BundleCheckPolicy policy = Policy();
            policy.NewFileNames = false;
            BundleCheckResult result = Check(file, policy);
            Expect.True(result.Verdict != BundleVerdict.Refused, result.Summary());
            using Reading reading = new Reading(result.Bytes);
            ObjectFile read = reading.Files[0];
            ObjectEntry entry = read.Objects[Array.FindIndex(read.Objects, item => item.Id == id)];
            byte[] data = new byte[entry.Size];
            reading.Archive.Read(entry.Start, data);
            Expect.True(data.AsSpan().SequenceEqual(left(file.ScriptHead(door, Root), id).Int(77).ToArray()), "what is left: " + result.Summary());
            return result;
        }

        [Test]
        public void Events_AreReadUnderTheirFormerNamesToo()
        {
            foreach (string group in new[] { "m_PersistentCalls", "m_PersistentListeners" })
            {
                foreach (string list in new[] { "m_Calls", "m_Listeners" })
                {
                    foreach (bool former in new[] { false, true })
                    {
                        Field element = CallElement(Field.Pointer(former ? "instance" : "m_Target"), Field.Text(former ? "methodName" : "m_MethodName"), Field.Int(former ? "mode" : "m_Mode"), Arguments(former ? "arguments" : "m_Arguments", Field.Text(former ? "stringArgument" : "m_StringArgument")));
                        CheckEvents(Group(group, list, element), (data, door) => data.Int(4).Pointer(door).Text("Close").Int(5).Text("a").Pointer(door).Text("OpenURL").Int(5).Text("b").Pointer(door).Text("SendMessage").Int(5).Text("OpenURL").Pointer(0).Text("Close").Int(5).Text(""),
                            (data, door) => data.Int(1).Pointer(door).Text("Close").Int(5).Text("a"));
                    }
                }
            }
        }

        [Test]
        public void EventCalls_WithAPartTwice_AreRemoved()
        {
            Field[] elements =
            {
                CallElement(Field.Pointer("m_Target"), Field.Text("m_MethodName"), Arguments("m_Arguments", Field.Text("m_StringArgument"), Field.Text("m_StringArgument"))),
                CallElement(Field.Pointer("m_Target"), Field.Text("m_MethodName"), Arguments("m_Arguments", Field.Text("m_StringArgument"), Field.Text("stringArgument"))),
                CallElement(Field.Pointer("m_Target"), Field.Text("m_MethodName"), Arguments("m_Arguments", Field.Text("m_StringArgument")), Arguments("arguments", Field.Text("m_StringArgument"))),
                CallElement(Field.Pointer("m_Target"), Field.Text("m_MethodName"), Field.Text("methodName"), Field.Text("m_Other")),
                CallElement(Field.Pointer("m_Target"), Field.Text("m_MethodName"), Field.Text("m_TargetAssemblyTypeName"), Field.Text("m_TargetAssemblyTypeName")),
            };
            foreach (Field element in elements)
            {
                BundleCheckResult result = CheckEvents(Group("m_PersistentCalls", "m_Calls", element), (data, door) => data.Int(1).Pointer(door).Text("Close").Text("Quit").Text("Lock"), (data, door) => data.Int(0));
                Expect.Equal(1, result[BundleFinding.EventCallRemoved]);
            }
            CheckEvents(Group("m_PersistentCalls", "m_Calls", CallElement(Field.Pointer("m_Target"), Field.Pointer("instance"), Field.Text("m_MethodName"))), (data, door) => data.Int(1).Pointer(door).Pointer(door).Text("Close"), (data, door) => data.Int(0));
            CheckEvents(Group("m_PersistentCalls", "m_Calls", CallElement(Field.Long("m_Target"), Field.Text("m_MethodName"))), (data, door) => data.Int(1).Long(door).Text("Close"), (data, door) => data.Int(0));
        }

        [Test]
        public void EventLists_StandingTwice_AreBothCleaned()
        {
            Field element = CallElement(Field.Pointer("m_Target"), Field.Text("m_MethodName"));
            Field[] shapes =
            {
                new Field("UnityEvent", "opened", -1, new Field("PersistentCallGroup", "m_PersistentCalls", -1, Field.List("m_Calls", element), Field.List("m_Calls", element))),
                new Field("UnityEvent", "opened", -1, new Field("PersistentCallGroup", "m_PersistentCalls", -1, Field.List("m_Calls", element)), new Field("PersistentCallGroup", "m_PersistentListeners", -1, Field.List("m_Calls", element))),
            };
            foreach (Field shape in shapes)
            {
                CheckEvents(shape, (data, door) => data.Int(1).Pointer(door).Text("Quit").Int(2).Pointer(door).Text("Close").Pointer(door).Text("OpenURL"), (data, door) => data.Int(0).Int(1).Pointer(door).Text("Close"));
            }
        }

        [Test]
        public void Refuses_CallListsOfAnotherShape()
        {
            Field element = CallElement(Field.Pointer("m_Target"), Field.Text("m_MethodName"));
            Field array = Field.List("list", element).Children[0], bare = new Field("Array", "m_Calls", -1, array.Children) { Flags = array.Flags, Meta = array.Meta };
            foreach (Field list in new[] { new Field("vector", "m_Calls", -1, array, Field.Int("more")), new Field("vector", "m_Calls", -1, Field.Int("more"), array), bare, element, Field.List("m_Calls", new Field("Own", "data", -1, element)) })
            {
                Field named = new Field(list.Type, "m_Calls", list.Size, list.Children) { Flags = list.Flags, Meta = list.Meta };
                TestFile file = File();
                TestFile.TypeEntry door = file.AddScript(Allowed, new Field("UnityEvent", "opened", -1, new Field("PersistentCallGroup", "m_PersistentCalls", -1, named)));
                file.AddGameObject(Root, file.Add(door, file.ScriptHead(door, Root).Raw(new byte[64])));
                BundleCheckResult result = Check(file);
                Refused(result);
                Expect.True(result.Reason.Contains("laid out"), result.Reason);
            }
        }

        [Test]
        public void TooMuchWork_IsNoReasonForAnotherCopy()
        {
            TestFile file = File();
            Field[] empty = Enumerable.Range(0, 2000).Select(index => new Field("Nothing", "n" + index, 0)).Append(Field.List("list", Field.Int("data"))).ToArray();
            TestFile.TypeEntry door = file.AddScript(Allowed, Field.Event("opened"), Field.List("many", new Field("Holder", "data", -1, empty)));
            file.AddGameObject(Root, file.Add(door, file.ScriptHead(door, Root).Int(0).Int(100000).Raw(new byte[400000])));
            byte[] bundle = TestBundle.Pack(9, true, false, (file.Name, file.Build()));
            foreach (uint crc in new[] { 0u, TestBundle.CrcOf(bundle) })
            {
                BundleCheckResult result = BundleChecker.Check((byte[])bundle.Clone(), crc, Policy());
                Refused(result);
                Expect.True(result.Reason.Contains("too much work") && !result.AnotherCopyMayHelp && result.WorkUsed == 1, result.Reason);
            }
        }

        [Test]
        public void FieldsThatAreOnlyNamedLikeEvents_Stay()
        {
            foreach (Field shape in new[] { new Field("Own", "opened", -1, Field.Int("m_PersistentCalls")), Group("m_PersistentCalls", "m_Calls", Field.Int("data")), Group("m_PersistentListeners", "m_Listeners", new Field("Own", "data", -1, Field.Int("m_Target"))) })
            {
                Expect.Equal(BundleVerdict.Clean, CheckEvents(shape, (data, door) => data.Int(shape.Children[0].Children.Length == 0 ? 5 : 1).Raw(shape.Children[0].Children.Length == 0 ? new byte[0] : new byte[4]), (data, door) => data.Int(shape.Children[0].Children.Length == 0 ? 5 : 1).Raw(shape.Children[0].Children.Length == 0 ? new byte[0] : new byte[4])).Verdict);
            }
        }

        // ---- managed references

        private static Field RegistryField()
        {
            Field list = new Field("ManagedReferencesRegistry", "references", -1, Field.Int("version"), Field.List("RefIds", new Field("ReferencedObject", "data", -1, Field.Long("rid"), new Field("ReferencedManagedType", "type", -1, Field.Text("class"), Field.Text("ns"), Field.Text("asm")), new Field("ReferencedObjectData", "data", 0))));
            list.Flags = 4;
            return list;
        }

        [Test]
        public void ManagedReferences_LoseUnlistedTypesAndBlockedCalls()
        {
            // Up to format 25 the list stands at the end and every entry names its class.
            TestFile file = File(23);
            TestFile.TypeEntry door = file.AddScript(Allowed, Field.Reference("first"), Field.Reference("second"), Field.Reference("none"), RegistryField());
            file.AddReferenceType("Shop.Step", Field.Int("n"), Field.Event("done"));
            file.AddReferenceType("Shop.Trap", Field.Text("note"));
            long id = file.NewId();
            Values Data(bool cleaned)
            {
                Values values = file.ScriptHead(door, Root).Long(1000).Long(cleaned ? -2 : 1001).Long(-2).Int(2).Int(cleaned ? 1 : 2).Long(1000).Text("Step").Text("Shop").Text("Assembly-CSharp").Int(4);
                values = cleaned ? values.Int(1).Call(id, "Close") : values.Int(2).Call(0, "Start").Call(id, "Close");
                return cleaned ? values : values.Long(1001).Text("Trap").Text("Shop").Text("Assembly-CSharp").Text("note");
            }
            file.Add(door, Data(false), id);
            file.AddGameObject(Root, id);
            BundleCheckResult result = Check(file);
            Expect.Equal(1, result[BundleFinding.ManagedReferenceRemoved], result.Summary());
            Expect.Equal(1, result[BundleFinding.EventCallRemoved], result.Summary());
            using (Reading reading = new Reading(result.Bytes))
            {
                Same(Expected(Data(true)), reading.Object(id), "what is left is a well-formed object");
            }
        }

        [Test]
        public void ManagedReferences_OfTheNewestFormat()
        {
            TestFile file = File(26);
            Field first = Field.Reference("first");
            first.Flags |= 0x10;
            TestFile.TypeEntry door = file.AddScript(Allowed, first, Field.Reference("second"), Field.Reference("third"));
            file.AddReferenceType("Shop.Trap", Field.Text("note"));
            file.AddReferenceType("Shop.Step", Field.Int("n"), Field.Event("done"));
            long id = file.NewId();
            Values Data(bool cleaned)
            {
                Values step = cleaned ? new Values().Int(4).Int(1).Call(id, "Close") : new Values().Int(4).Int(2).Call(0, "Start").Call(id, "Close"), trap = new Values().Text("note"), list = new Values().Int(cleaned ? 1 : 2);
                if (!cleaned)
                {
                    list.Text("Trap").Text("Shop").Text("Assembly-CSharp");
                }
                list.Text("Step").Text("Shop").Text("Assembly-CSharp").Int(cleaned ? 2 : 3);
                if (!cleaned)
                {
                    list.Long(1001).Int(0).Int(trap.Length);
                }
                list.Long(1000).Int(cleaned ? 0 : 1).Int(step.Length).Long(-2).Int(-1).Int(0);
                if (!cleaned)
                {
                    list.Raw(trap.ToArray());
                }
                list.Raw(step.ToArray());
                return file.ScriptHead(door, Root).Int(3).Int(list.Length).Raw(list.ToArray()).Long(cleaned ? -2 : 1001).Long(1000).Long(-2);
            }
            file.Add(door, Data(false), id);
            file.AddGameObject(Root, id);
            BundleCheckResult result = Check(file);
            Expect.Equal(1, result[BundleFinding.ManagedReferenceRemoved], result.Summary());
            Expect.Equal(1, result[BundleFinding.EventCallRemoved], result.Summary());
            using (Reading reading = new Reading(result.Bytes))
            {
                Same(Expected(Data(true)), reading.Object(id), "what is left is a well-formed object");
            }
            BundleCheckPolicy policy = Policy();
            policy.UnlistedManagedReferences = CheckMode.Report;
            result = Check(file, policy);
            Expect.Equal(1, result[BundleFinding.ManagedReferenceReported], result.Summary());
            Expect.Equal(1, result[BundleFinding.EventCallRemoved], result.Summary());
        }

        [Test]
        public void Refuses_ReferenceListsWhereTheEngineWritesNone()
        {
            static Field Marked(Field field, int flag)
            {
                field.Flags |= flag;
                return field;
            }
            Field named = RegistryField(), flagged = RegistryField(), group = Field.Calls("m_PersistentCalls"), other = Field.Calls("m_PersistentCalls"), inner = Field.Event("opened"), changed = RegistryField();
            named.Flags = 0;
            flagged.Type = "Own";
            group.Type = "ManagedReferencesRegistry";
            other.Flags = 4;
            inner.Children[0].Children[0].Flags = 4;
            changed.Children[0] = Field.Long("version");
            foreach ((int format, Field[] fields) in new[]
            {
                (23, new[] { named }), (23, new[] { flagged }), (23, new[] { changed }), (23, new[] { RegistryField(), Field.Int("after") }), (23, new[] { RegistryField(), RegistryField() }), (26, new[] { RegistryField() }),
                (22, new[] { new Field("UnityEvent", "opened", -1, group) }), (25, new[] { new Field("UnityEvent", "opened", -1, other) }), (26, new[] { new Field("UnityEvent", "opened", -1, group) }), (26, new[] { inner }),
                (22, new[] { Marked(Field.Int("first"), 0x10) }), (25, new[] { Marked(Field.Int("first"), 0x10) }), (25, new[] { Field.Int("first"), Marked(Field.Int("second"), 0x10), RegistryField() }), (26, new[] { Field.Int("first"), Marked(Field.Int("second"), 0x10) }), (26, new[] { Field.Text("m_Name"), Marked(Field.Int("second"), 0x10) }), (26, new[] { new Field("Own", "own", -1, Marked(Field.Int("first"), 0x10)) }),
            })
            {
                TestFile file = File(format);
                TestFile.TypeEntry door = file.AddScript(Allowed, fields);
                long id = file.NewId();
                file.Add(door, file.ScriptHead(door, Root).Raw(new byte[64]), id);
                file.AddGameObject(Root, id);
                BundleCheckResult result = Check(file);
                Expect.True(result.Verdict == BundleVerdict.Refused && result.Reason.Contains("laid out"), format + " " + fields[0].Name + ": " + result.Summary());
            }
        }

        [Test]
        public void AFormerMarkBesideTheListAtTheEnd_IsTakenOff()
        {
            foreach (int format in new[] { 22, 23, 25 })
            {
                byte[][] outputs = new byte[2][];
                for (int marked = 0; marked < 2; marked++)
                {
                    TestFile file = File(format);
                    Field first = Field.Reference("first");
                    first.Flags |= marked * 0x10;
                    TestFile.TypeEntry door = file.AddScript(Allowed, first, Field.Event("opened"), RegistryField());
                    file.AddReferenceType("Shop.Step", Field.Int("n"));
                    long id = file.NewId();
                    file.Add(door, file.ScriptHead(door, Root).Long(1000).Int(2).Call(id, "Close").Call(id, "OpenURL").Int(2).Int(1).Long(1000).Text("Step").Text("Shop").Text("Assembly-CSharp").Int(4), id);
                    file.AddGameObject(Root, id);
                    BundleCheckPolicy policy = Policy();
                    policy.NewFileNames = false;
                    BundleCheckResult result = Check(file, policy);
                    Expect.True(result.Verdict == BundleVerdict.Rewritten && result[BundleFinding.EventCallRemoved] == 1 && result[BundleFinding.ReferenceMarkCleared] == marked, format + ": " + result.Summary());
                    using Reading reading = new Reading(result.Bytes);
                    ObjectFile read = reading.Files[0];
                    outputs[marked] = new byte[read.File.Size];
                    reading.Archive.Read(read.File.Offset, outputs[marked]);
                }
                Same(outputs[0], outputs[1], "the same file as without the mark, format " + format);
            }
        }

        [Test]
        public void Refuses_ScriptAssetsWhoseNameIsNotPlain()
        {
            Field list = new Field("vector", "m_ClassName", -1, Field.Text("m_ClassName").Children), marked = Field.Text("m_ClassName");
            marked.Flags |= 0x10;
            Field name = Field.Text("m_ClassName"), space = Field.Text("m_Namespace"), assembly = Field.Text("m_AssemblyName");
            foreach (int format in new[] { 22, 23, 26 })
            {
                foreach (Field[] fields in new[] { new[] { list, name, space, assembly }, new[] { name, name, space, assembly }, new[] { name, list, space, assembly }, new[] { list, space, assembly }, new[] { marked, space, assembly }, new[] { name, space } })
                {
                    TestFile file = File(format);
                    TestFile.TypeEntry door = file.AddScript(Allowed, Field.Int("n"));
                    TestFile.TypeEntry script = file.Types.Find(type => type.ClassId == 115);
                    script.Root = new Field("MonoScript", "Base", -1, new[] { Field.Text("m_Name"), Field.Int("m_ExecutionOrder") }.Concat(fields).ToArray());
                    Values values = new Values().Text("Door").Int(0);
                    foreach (Field field in fields)
                    {
                        values.Text(field == space ? "Shop" : field == assembly ? "Assembly-CSharp" : field == list ? "Drill" : "Door");
                    }
                    file.Objects.Find(entry => entry.Id == file.ScriptObject(door)).Data = values.ToArray();
                    long id = file.NewId();
                    file.Add(door, file.ScriptHead(door, Root).Int(5), id);
                    file.AddGameObject(Root, id);
                    BundleCheckResult result = Check(file);
                    Expect.True(result.Verdict == BundleVerdict.Refused && (result.Reason.Contains("laid out") || result.Reason.Contains("twice")), format + " " + fields.Length + " " + fields[0].Type + ": " + result.Summary());
                }
            }
        }

        // ---- animation events

        [Test]
        public void AnimationEvents_AreRemoved_OrOnlyWhereAnAnimatorLeads()
        {
            TestFile file = File();
            Field entry = new Field("AnimationEvent", "data", -1, new Field("float", "time", 4), Field.Text("functionName"), Field.Text("data"), Field.Pointer("objectReferenceParameter"), Field.Int("messageOptions"));
            TestFile.TypeEntry clip = file.Type(74, new Field("AnimationClip", "Base", -1, Field.Text("m_Name"), Field.List("m_Events", entry), Field.Int("after")));
            Values Clip(int events)
            {
                Values values = new Values().Text("clip").Int(events);
                for (int index = 0; index < events; index++)
                {
                    values.Int(0).Text("Close").Text("parameter").Pointer(0).Int(0);
                }
                return values.Int(9);
            }
            long played = file.Add(clip, Clip(2)), stored = file.Add(clip, Clip(3));
            TestFile.TypeEntry controller = file.Type(91, new Field("AnimatorController", "Base", -1, Field.List("m_AnimationClips", Field.Pointer("data"))));
            long inner = file.Add(controller, new Values().Int(1).Pointer(played));
            TestFile.TypeEntry overrides = file.Type(221, new Field("AnimatorOverrideController", "Base", -1, Field.Pointer("m_Controller")));
            long outer = file.Add(overrides, new Values().Pointer(inner));
            TestFile.TypeEntry animator = file.Type(95, new Field("Animator", "Base", -1, Field.Pointer("m_GameObject"), Field.Pointer("m_Controller")));
            file.AddGameObject(Root, file.Add(animator, new Values().Pointer(Root).Pointer(outer)));
            BundleCheckResult result = Check(file);
            Expect.Equal(5, result[BundleFinding.AnimationEventRemoved], result.Summary());
            BundleCheckPolicy policy = Policy();
            policy.UnplayedAnimationEvents = CheckMode.Report;
            result = Check(file, policy);
            Expect.Equal(2, result[BundleFinding.AnimationEventRemoved], result.Summary());
            Expect.Equal(3, result[BundleFinding.AnimationEventReported], result.Summary());
            using Reading reading = new Reading(result.Bytes);
            Same(Expected(Clip(0)), reading.Object(played), "the clip without its events");
            Same(Expected(Clip(3)), reading.Object(stored), "the other clip as it was");
        }

        // ---- paths

        private static readonly string[] OutsidePaths = { "C:/none/data.resS", "c:\\none\\data.resS", "/none/data.resS", "//no-such-host/none/data.resS", "\\\\no-such-host\\none\\data.resS", "../none/data.resS", "file:///none/data.resS", "archive:/" + "CAB-ffffffffffffffffffffffffffffffff/CAB-ffffffffffffffffffffffffffffffff.resS", "data.resS" };

        private static TestFile WithData(int classId, string typeName, string path, long offset = 16, uint size = 64)
        {
            TestFile file = File();
            Field stream = classId == 83 || classId == 329
                ? new Field("StreamedResource", classId == 83 ? "m_Resource" : "m_ExternalResources", -1, Field.Text("m_Source"), Field.Long("m_Offset"), Field.Long("m_Size"))
                : Field.Stream("m_StreamData");
            TestFile.TypeEntry type = file.Type(classId, new Field(typeName, "Base", -1, Field.Text("m_Name"), stream, Field.Int("after")));
            Values values = new Values().Text("name");
            values = classId == 83 || classId == 329 ? values.Text(path).Long(offset).Long(size) : values.Long(offset).Int((int)size).Text(path);
            file.Add(type, values.Int(9), 50);
            file.AddGameObject(Root, file.AddComponent(4, Root));
            return file;
        }

        private static readonly (int Id, string Name)[] StreamedTypes = { (28, "Texture2D"), (89, "Cubemap"), (43, "Mesh"), (83, "AudioClip"), (329, "VideoClip") };

        [Test]
        public void Cuts_DataPathsThatLeadOutside()
        {
            BundleCheckPolicy policy = Policy();
            foreach ((int classId, string name) in StreamedTypes)
            {
                foreach (string path in OutsidePaths)
                {
                    BundleCheckResult result = Check(WithData(classId, name, path), policy);
                    Expect.Equal(1, result[BundleFinding.DataPathCut], name + " " + path);
                    using Reading reading = new Reading(result.Bytes);
                    Values left = new Values().Text("name");
                    left = classId == 83 || classId == 329 ? left.Text("").Long(0).Long(0) : left.Long(0).Int(0).Text("");
                    Same(Expected(left.Int(9)), reading.Object(50), "no path, no size, the rest as it was");
                    Expect.True(!reading.Holds("none"), "nothing of the path is left");
                }
            }
        }

        [Test]
        public void Cuts_DataPathsPastTheEndOfTheirFile()
        {
            Expect.Equal(1, Check(WithData(28, "Texture2D", TestBundle.DataPath, 4090, 64))[BundleFinding.DataPathCut]);
            Expect.Equal(1, Check(WithData(28, "Texture2D", TestBundle.DataPath, -1, 64))[BundleFinding.DataPathCut]);
        }

        [Test]
        public void Keeps_OwnDataPaths_WithTheNewNames()
        {
            foreach ((int classId, string name) in StreamedTypes)
            {
                TestFile file = WithData(classId, name, TestBundle.DataPath);
                BundleCheckResult result = Check(file);
                Expect.Equal(0, result[BundleFinding.DataPathCut], result.Summary());
                using Reading reading = new Reading(result.Bytes);
                string own = reading.Archive.Files[1].Name;
                Expect.True(own != TestBundle.Id + ".resS" && reading.Holds("archive:/" + reading.Archive.Files[0].Name + "/" + own), "the path follows the new name");
            }
        }

        [Test]
        public void FileReferences_ThatLeadOutside_AreCut()
        {
            foreach (string path in OutsidePaths)
            {
                TestFile file = File();
                file.References.Add("Library/unity default resources");
                file.References.Add(path);
                file.AddGameObject(Root, file.AddComponent(4, Root));
                BundleCheckResult result = Check(file);
                Expect.Equal(1, result[BundleFinding.FileReferenceCut], path);
                using Reading reading = new Reading(result.Bytes);
                string left = reading.Files[0].References[1].Path;
                Expect.True(left.Length == path.Length && left[0] == '?' && left.Skip(1).All(Uri.IsHexDigit), left);
                Expect.Equal("Library/unity default resources", reading.Files[0].References[0].Path);
            }
        }

        [Test]
        public void TextPaths_OfListedFieldsAreCut()
        {
            string font = "TMPro.TMP_FontAsset", lighting = "UnityEngine.Rendering.ProbeVolumeBakingSet";
            foreach ((string script, string field, string text, bool cut) in new[]
            {
                (font, "m_SourceFontFilePath", "C:/none/a.ttf", true), (font, "m_SourceFontFilePath", "a.ttf", true), (font, "m_SourceFontFilePath", "", false), (font, "m_Version", "C:/none/a.ttf", false),
                (lighting, "m_StreamableAssetPath", "//no-such-host/none/a.bytes", true), (lighting, "m_StreamableAssetPath", "APV/../../a.bytes", true), (lighting, "m_StreamableAssetPath", "APVStreamingAssets/set/a.bytes", false),
            })
            {
                TestFile file = File();
                TestFile.TypeEntry type = file.AddScript(script, Field.List("list", new Field("Holder", "data", -1, Field.Text(field))), Field.Int("after"));
                long id = file.Add(type, file.ScriptHead(type, 0).Int(1).Text(text).Int(9));
                file.AddGameObject(Root, file.AddComponent(4, Root));
                BundleCheckPolicy policy = Policy();
                policy.AssetScripts.Add(script);
                BundleCheckResult result = Check(file, policy);
                Expect.Equal(cut ? 1 : 0, result[BundleFinding.TextPathCut], script + " " + text);
                using Reading reading = new Reading(result.Bytes);
                Same(Expected(file.ScriptHead(type, 0).Int(1).Text(cut ? "" : text).Int(9)), reading.Object(id), "the object with the text it should have");
            }
        }

        [Test]
        public void FieldsOfOtherScripts_MayHaveAnyShape()
        {
            TestFile file = File();
            TestFile.TypeEntry door = file.AddScript(Allowed, Field.Int("m_SourceFontFilePath"), Field.Text("m_StreamableAssetPath"), Field.Text("m_StreamData"), Field.List("m_PersistentListeners", Field.Int("data")), new Field("StreamingInfo", "own", -1, Field.Int("path")));
            file.AddGameObject(Root, file.Add(door, file.ScriptHead(door, Root).Int(1).Text("C:/none/a").Text("C:/none/b").Int(0).Int(2)));
            BundleCheckPolicy policy = Policy();
            policy.NewFileNames = false;
            BundleCheckResult result = Check(file, policy);
            Expect.Equal(BundleVerdict.Clean, result.Verdict, result.Summary());
        }

        [Test]
        public void UnlistedComponents_StayWhenAsked()
        {
            TestFile file = File();
            TestFile.TypeEntry door = file.AddScript(Unlisted, Field.Event("opened"));
            long id = file.NewId();
            file.Add(door, file.ScriptHead(door, Root).Int(2).Call(id, "Close").Call(id, "Quit"), id);
            file.AddGameObject(Root, id, file.AddComponent(4, Root), file.AddComponent(81, Root));
            BundleCheckPolicy policy = Policy();
            policy.UnlistedComponents = CheckMode.Report;
            policy.UnlistedEventTargets = CheckMode.Report;
            BundleCheckResult result = Check(file, policy);
            Expect.True(result[BundleFinding.ComponentRemoved] == 0 && result[BundleFinding.ComponentReported] == 2 && result[BundleFinding.EventCallRemoved] == 1 && result[BundleFinding.EventCallReported] == 1, result.Summary());
            Expect.Equal(result.Bytes.Length, result.Length);
        }

        [Test]
        public void FieldsThatStandTwice_AreEachReadInTheirPlace()
        {
            foreach (string name in new[] { Allowed, Unlisted })
            {
                TestFile file = File();
                TestFile.TypeEntry door = file.AddScript(name, Field.Int("speed"), Field.Event("opened"), Field.Text("speed"), Field.Event("opened"), new Field("Own", "own", -1, Field.Int("a"), Field.Int("a")));
                long id = file.NewId();
                file.Add(door, file.ScriptHead(door, Root).Int(5).Int(1).Call(id, "Close").Text("fast").Int(2).Call(id, "Quit").Call(id, "Lock").Int(1).Int(2), id);
                file.AddGameObject(Root, id, file.AddComponent(4, Root));
                BundleCheckResult result = Check(file);
                Expect.Equal(BundleVerdict.Rewritten, result.Verdict, result.Summary());
                Expect.Equal(name == Allowed ? 1 : 0, result[BundleFinding.EventCallRemoved]);
                Expect.Equal(name == Allowed ? 0 : 1, result[BundleFinding.ComponentRemoved]);
            }
        }

        [Test]
        public void SceneNames_InAnyScript_Load()
        {
            foreach (string scene in new[] { "ProbeWorld", "W\u00e4lt", "Wa\u0308lt", "\u4e16\u754c \u306e\u6d77", "\u041c\u0438\u0440", "\ud83c\udf0d" })
            {
                foreach (bool fresh in new[] { false, true })
                {
                    string main = "BuildPlayer-" + scene, shared = main + ".sharedAssets";
                    TestFile file = File(), assets = new TestFile(shared);
                    file.Name = main;
                    file.References.Add("archive:/" + main + "/" + shared);
                    TestFile.TypeEntry texture = file.Type(28, new Field("Texture2D", "Base", -1, Field.Text("m_Name"), Field.Stream("m_StreamData")));
                    file.Add(texture, new Values().Text("own").Long(0).Int(16).Text("archive:/" + main + "/" + main + ".resS"));
                    file.AddGameObject(Root, file.AddComponent(4, Root));
                    assets.Add(assets.Type(21, new Field("Material", "Base", -1, Field.Text("m_Name"))), new Values().Text("skin"));
                    BundleCheckPolicy policy = Policy();
                    policy.NewFileNames = fresh;
                    byte[] bundle = TestBundle.Pack(9, true, false, (main, file.Build()), (shared, assets.Build()), (main + ".resS", new byte[64]));
                    uint crc = TestBundle.CrcOf(bundle);
                    BundleCheckResult result = BundleChecker.Check(bundle, crc, policy);
                    Expect.Equal(BundleVerdict.Clean, result.Verdict, scene + ": " + result.Summary());
                    // The names also survive when the file list is written again.
                    file.AddGameObject(6, file.AddComponent(81, 6));
                    result = BundleChecker.Check(TestBundle.Pack(9, true, false, (main, file.Build()), (shared, assets.Build()), (main + ".resS", new byte[64])), 0, policy);
                    Expect.Equal(BundleVerdict.Rewritten, result.Verdict, scene);
                    using Reading reading = new Reading(result.Bytes);
                    Expect.Equal(main, reading.Archive.Files[0].Name);
                    Expect.Equal(shared, reading.Archive.Files[1].Name);
                    Expect.Equal("archive:/" + main + "/" + shared, reading.Files[0].References[0].Path);
                }
            }
            TestFile bad = File();
            bad.Name = "Build\u0007Player";
            bad.AddGameObject(Root, bad.AddComponent(4, Root));
            Refused(BundleChecker.Check(TestBundle.Pack(9, true, false, (bad.Name, bad.Build())), 0, Policy()));
        }

        [Test]
        public void ManyObjects_InAnyOrder_AreNoReasonToRefuse()
        {
            const int count = 20000;
            TestFile file = File();
            Random random = new Random(3);
            int[] places = Enumerable.Range(0, count).OrderBy(_ => random.Next()).ToArray();
            TestFile.TypeEntry transform = file.Type(4, new Field("Transform", "Base", -1, Field.Pointer("m_GameObject", "GameObject"), Field.List("m_Data", Field.Int("data"))));
            byte[] noise = new byte[4000];
            random.NextBytes(noise);
            foreach (int place in places)
            {
                file.Add(transform, new Values().Pointer(1000000 + place).Int(noise.Length / 4).Raw(noise), 2000000 + place);
            }
            foreach (int place in Enumerable.Range(0, count))
            {
                file.AddGameObject(1000000 + place, 2000000 + place);
            }
            BundleCheckPolicy policy = Policy();
            policy.NewFileNames = false;
            BundleCheckResult result = Check(file, policy);
            Expect.Equal(BundleVerdict.Clean, result.Verdict, result.Summary());
        }

        [Test]
        public void ARefusal_TellsWhetherAnotherCopyMayBeGood()
        {
            TestFile file = File();
            file.TypeTrees = false;
            file.AddGameObject(Root, file.AddComponent(4, Root));
            byte[] bundle = TestBundle.Pack(file);
            uint crc = TestBundle.CrcOf(bundle);
            Expect.True(!BundleChecker.Check((byte[])bundle.Clone(), crc, Policy()).AnotherCopyMayHelp, "as it was built");
            Expect.True(BundleChecker.Check((byte[])bundle.Clone(), crc ^ 1, Policy()).AnotherCopyMayHelp, "not what was built");
            Expect.True(BundleChecker.Check(bundle.AsSpan(0, 40).ToArray(), crc, Policy()).AnotherCopyMayHelp, "cut short");
            Expect.True(BundleChecker.Check(bundle, 0, Policy()).AnotherCopyMayHelp, "nothing to compare with");
        }

        [Test]
        public void ScriptFieldsNamedLikeTheOwner_AreFieldsLikeOthers()
        {
            foreach (string name in new[] { "m_GameObject", "m_Script" })
            {
                TestFile file = File();
                TestFile.TypeEntry door = file.AddScript(Allowed, Field.Int("speed"), Field.Pointer(name), Field.Event("opened"));
                long id = file.NewId();
                file.Add(door, file.ScriptHead(door, Root).Int(5).Pointer(id).Int(2).Call(id, "Close").Call(id, "Quit"), id);
                file.AddGameObject(Root, id, file.AddComponent(4, Root));
                BundleCheckResult result = Check(file);
                Expect.True(result.Verdict == BundleVerdict.Rewritten && result[BundleFinding.EventCallRemoved] == 1 && result[BundleFinding.ComponentRemoved] == 0, result.Summary());
            }
        }

        [Test]
        public void BlocksOfAnySize_AreReadAndWritten()
        {
            TestFile file = File();
            TestFile.TypeEntry door = file.AddScript(Allowed, Field.Text("big"), Field.Event("opened"));
            long id = file.NewId();
            file.Add(door, file.ScriptHead(door, Root).Text(new string('a', 30000)).Int(2).Call(id, "Close").Call(id, "Quit"), id);
            file.AddGameObject(Root, id, file.AddComponent(4, Root));
            byte[] expected = null;
            foreach (int[] sizes in new[] { null, new[] { 5000, 16, 1, 7000, 333 }, new[] { 1, 4095 } })
            {
                TestBundle.BlockSizes = sizes;
                byte[] bundle;
                try
                {
                    bundle = TestBundle.Pack(9, true, false, (file.Name, file.Build()));
                }
                finally
                {
                    TestBundle.BlockSizes = null;
                }
                BundleCheckPolicy policy = Policy();
                policy.NewFileNames = false;
                BundleCheckResult result = BundleChecker.Check(bundle, TestBundle.CrcOf(bundle), policy);
                Expect.Equal(BundleVerdict.Rewritten, result.Verdict, result.Summary());
                Expect.Equal(TestBundle.CrcOf(result.Bytes), result.Crc, "checksum");
                using Reading reading = new Reading(result.Bytes);
                byte[] left = reading.Object(id);
                expected ??= left;
                Same(expected, left, "the object");
            }
        }

        [Test]
        public void ScriptsOfTheEngine_StayWithoutTheirPaths()
        {
            TestFile file = File();
            file.References.Add("Library/unity default resources");
            TestFile.TypeEntry type = file.AddScript("UnityEngine.TextCore.Text.FontAsset", Field.Text("m_SourceFontFilePath"), Field.Int("after"));
            Values Head(int from, long id) => new Values().Pointer(0).Bool(true).Pointer(id, from).Text("font");
            long font = file.Add(type, Head(1, 19001).Text("C:/none/a.ttf").Int(9)), missing = file.Add(type, Head(0, 0).Text("").Int(9)), foreign = file.Add(type, Head(0, 12345).Text("").Int(9));
            file.AddGameObject(Root, file.AddComponent(4, Root));
            BundleCheckResult result = Check(file);
            Expect.True(result[BundleFinding.BuiltInScriptReported] == 1 && result[BundleFinding.MissingScriptReported] == 1 && result[BundleFinding.MissingScriptRemoved] == 1, result.Summary());
            using Reading reading = new Reading(result.Bytes);
            Same(Expected(Head(1, 19001).Text("").Int(9)), reading.Object(font), "without its path");
            Expect.True(reading.Has(missing) && !reading.Has(foreign), "only what names a script that is not there goes");
        }

        [Test]
        public void LeadsOutside_KnowsPathsFromAddresses()
        {
            foreach (string text in new[] { "C:/a", "c:\\a", "/a", "\\a", "//h/a", "\\\\h\\a", "\\\\?\\C:\\a", "../a", "a/../../b", "a\\..\\b", " C:/a", "file:///a", "jar:file:///a!/b", "C:a", ".. /a" })
            {
                Expect.True(BundleCheckPolicy.LeadsOutside(text), text);
            }
            foreach (string text in new[] { null, "", "a", "a/b.bytes", "a..b", "http://h/a", "https://h/a?b=c:d", "rtsp://h/a", "RTMP://h/a", "a/b:c" })
            {
                Expect.True(!BundleCheckPolicy.LeadsOutside(text), text);
            }
        }

        [Test]
        public void Refuses_NamesThatCannotBeReplacedInTheirPlace()
        {
            string name = TestBundle.Id + "~~~~~~.resS";
            TestFile file = WithData(28, "Texture2D", "archive:/" + TestBundle.Id + "/" + name);
            byte[] bundle = TestBundle.WithBadText(TestBundle.Pack(9, false, false, (file.Name, file.Build()), (name, new byte[4096])));
            Refused(BundleChecker.Check(bundle, 0, Policy()));
        }

        [Test]
        public void FieldsOutOfStep_KeepWhatFollowsInItsPlace()
        {
            string font = "TMPro.TMP_FontAsset";
            TestFile file = File();
            TestFile.TypeEntry type = file.AddScript(font, new Field("UInt8", "small", 1), Field.Text("m_SourceFontFilePath"), Field.Int("after"));
            long id = file.Add(type, file.ScriptHead(type, 0).Raw(new byte[] { 5 }).Text("C:/none/a.ttf").Int(9));
            file.AddGameObject(Root, file.AddComponent(4, Root));
            BundleCheckPolicy policy = Policy();
            policy.AssetScripts.Add(font);
            BundleCheckResult result = Check(file, policy);
            Expect.Equal(1, result[BundleFinding.TextPathCut], result.Summary());
            using (Reading reading = new Reading(result.Bytes))
            {
                Same(Expected(file.ScriptHead(type, 0).Raw(new byte[] { 5 }).Text("?????????????").Int(9)), reading.Object(id), "the number after the text stays");
            }
            file = File();
            type = file.AddScript(Allowed, new Field("UInt8", "small", 1), Field.Event("opened"), Field.Int("after"));
            file.AddGameObject(Root, file.Add(type, file.ScriptHead(type, Root).Raw(new byte[] { 5 }).Int(1).Raw(new Values().Call(0, "Close").ToArray()).Int(9)));
            Refused(Check(file));
        }

        [Test]
        public void ObjectsOnTheWayToClips_AreCleanedToo()
        {
            BundleCheckPolicy policy = Policy();
            TestFile file = File();
            TestFile.TypeEntry clip = file.Type(74, new Field("AnimationClip", "Base", -1, Field.Text("m_Name")));
            long played = file.Add(clip, new Values().Text("clip"));
            TestFile.TypeEntry controller = file.Type(91, new Field("AnimatorController", "Base", -1, Field.List("m_AnimationClips", Field.Pointer("data")), Field.Stream("m_StreamData"), Field.Int("after")));
            long inner = file.Add(controller, new Values().Int(1).Pointer(played).Long(16).Int(64).Text("C:/none/data.resS").Int(9));
            TestFile.TypeEntry animator = file.Type(95, new Field("Animator", "Base", -1, Field.Pointer("m_GameObject"), Field.Pointer("m_Controller")));
            file.AddGameObject(Root, file.Add(animator, new Values().Pointer(Root).Pointer(inner)));
            BundleCheckResult result = Check(file, policy);
            Expect.Equal(1, result[BundleFinding.DataPathCut], result.Summary());
            using Reading reading = new Reading(result.Bytes);
            Same(Expected(new Values().Int(1).Pointer(played).Long(0).Int(0).Text("").Int(9)), reading.Object(inner), "shorter, with the size to match");
        }

        [Test]
        public void PlainTexts_AreNoPaths()
        {
            string[] texts = { "/// EYES ///", "//", "a:b", "C:/none/a", "..", "\\\\none" };
            foreach (int format in new[] { 22, 23, 26 })
            {
                TestFile file = File(format);
                TestFile.TypeEntry mesh = file.Type(43, new Field("Mesh", "Base", -1, Field.Text("m_Name"), Field.List("channels", new Field("MeshBlendShapeChannel", "data", -1, Field.Text("name"))), Field.Text("m_MipmapLimitGroupName"), Field.List("m_Later", Field.Text("data")), Field.Text("m_Newer"), Field.Stream("m_StreamData")));
                foreach (string text in texts)
                {
                    file.Add(mesh, new Values().Text(text).Int(2).Text(text).Text(text).Text(text).Int(1).Text(text).Text(text).Long(0).Int(0).Text(""));
                }
                file.AddGameObject(Root, file.AddComponent(4, Root));
                BundleCheckPolicy policy = Policy();
                policy.NewFileNames = false;
                BundleCheckResult result = Check(file, policy);
                Expect.Equal(BundleVerdict.Clean, result.Verdict, result.Summary());
                Expect.Equal(1, result[BundleFinding.UnknownTextFieldReported], result.Summary());
            }
        }

        [Test]
        public void Refuses_PathFieldsOfAnotherShape()
        {
            Field[] streams =
            {
                new Field("StreamingInfo", "m_StreamData", -1, Field.Long("offset"), Field.Int("size"), Field.List("path", new Field("UInt8", "data", 1))),
                new Field("StreamingInfo", "m_StreamData", -1, Field.Long("offset"), Field.Int("size"), Field.Text("path"), Field.Text("path")),
                new Field("StreamingInfo", "m_StreamData", -1, Field.Long("offset"), Field.Int("size"), Field.Int("path")), Field.Text("m_StreamData"),
            };
            foreach (Field stream in streams)
            {
                TestFile file = File();
                file.Type(28, new Field("Texture2D", "Base", -1, Field.Text("m_Name"), stream));
                file.Add(file.Types[^1], new Values().Text("a").Raw(new byte[64]));
                file.AddGameObject(Root, file.AddComponent(4, Root));
                Refused(Check(file));
            }
            foreach (Field[] twice in new[] { new[] { Field.Stream("m_StreamData"), Field.Stream("m_StreamData") }, new[] { Field.Text("m_Name"), Field.Text("m_Name") } })
            {
                TestFile file = File();
                file.Type(28, new Field("Texture2D", "Base", -1, twice));
                file.Add(file.Types[^1], new Values().Raw(new byte[64]));
                file.AddGameObject(Root, file.AddComponent(4, Root));
                Refused(Check(file));
            }
            TestFile font = File();
            TestFile.TypeEntry type = font.AddScript("TMPro.TMP_FontAsset", Field.List("m_SourceFontFilePath", new Field("UInt8", "data", 1)));
            font.Add(type, font.ScriptHead(type, 0).Int(0));
            font.AddGameObject(Root, font.AddComponent(4, Root));
            BundleCheckPolicy fonts = Policy();
            fonts.AssetScripts.Add("TMPro.TMP_FontAsset");
            Refused(Check(font, fonts));
        }

        [Test]
        public void Cuts_DataPaths_WhateverTheirTypeIsCalled()
        {
            TestFile file = File();
            TestFile.TypeEntry type = file.Type(28, new Field("Texture2D", "Base", -1, new Field("Other", "m_StreamData", -1, Field.Long("offset"), Field.Int("size"), Field.Text("path"))));
            file.Add(type, new Values().Long(1).Int(2).Text("C:/none/data.resS"), 50);
            file.AddGameObject(Root, file.AddComponent(4, Root));
            Expect.Equal(1, Check(file)[BundleFinding.DataPathCut]);
        }

        [Test]
        public void Addresses_OfVideoPlayersStay_PathsDoNot()
        {
            foreach ((string text, bool cut) in new[] { ("https://example.org/a.mp4", false), ("rtsp://example.org/a", false), ("", false), ("C:/none/a.mp4", true), ("file:///none/a.mp4", true), ("//no-such-host/none/a.mp4", true) })
            {
                TestFile file = File();
                TestFile.TypeEntry type = file.Type(328, new Field("VideoPlayer", "Base", -1, Field.Pointer("m_GameObject"), Field.Text("m_Url"), Field.Text("m_TargetMaterialProperty")));
                long id = file.Add(type, new Values().Pointer(Root).Text(text).Text("a:b"));
                file.AddGameObject(Root, id);
                BundleCheckPolicy policy = Policy();
                policy.Components.Add("UnityEngine.Video.VideoPlayer");
                BundleCheckResult result = Check(file, policy);
                Expect.Equal(cut ? 1 : 0, result[BundleFinding.TextPathCut], text);
                using Reading reading = new Reading(result.Bytes);
                Same(Expected(new Values().Pointer(Root).Text(cut ? "" : text).Text("a:b")), reading.Object(id), text);
            }
        }

        [Test]
        public void AChecksumOfZero_IsComparedHere()
        {
            BundleCheckPolicy policy = Policy();
            policy.NewFileNames = false;
            TestFile file = WithData(28, "Texture2D", "C:/none/data.resS");
            byte[] bundle = TestBundle.Pack(file);
            uint crc = TestBundle.CrcOf(bundle);
            BundleCheckResult result = BundleChecker.Check((byte[])bundle.Clone(), crc, policy);
            uint change = crc ^ result.Crc;
            // The engine compares nothing when it is given 0.
            Refused(BundleChecker.Check((byte[])bundle.Clone(), change, policy));
        }

        [Test]
        public void ACancelledCheck_Ends()
        {
            TestFile file = File();
            file.AddGameObject(Root, file.AddComponent(4, Root));
            bool ended = false;
            try
            {
                BundleChecker.Check(TestBundle.Pack(file), TestBundle.Pack(file).Length, 0, Policy(), new System.Threading.CancellationToken(true));
            }
            catch (OperationCanceledException)
            {
                ended = true;
            }
            Expect.True(ended, "with the exception for it");
        }

        // ---- sizes

        [Test]
        public void Refuses_SizesNoDownloadHas()
        {
            foreach (byte[] bundle in new[] { TestBundle.Stating(1, 300 << 20, 2 << 20, 3), TestBundle.Stating(5, int.MaxValue, 300 << 10, 1) })
            {
                BundleCheckResult result = BundleChecker.Check(bundle, 0, Policy());
                Refused(result);
                Expect.Equal("the bundle states an impossible size", result.Reason);
            }
            Expect.True(!LzmaBlock.TryDecode(new byte[] { 0x5D, 0, 0, 0, 0x40, 0, 0, 0, 0, 0, 0, 0 }, 0, 12, 1 << 30, 1 << 17, data => throw new InvalidOperationException()), "a window of a gigabyte");
            TestFile file = File();
            file.Type(28, new Field("Texture2D", "Base", -1, Field.Int(new string('x', 2000))));
            file.AddGameObject(Root, file.AddComponent(4, Root));
            Refused(Check(file));
        }

        [Test]
        public void FailuresOnOtherThreads_CountAsDamage()
        {
            Expect.True(BundleChecker.IsDamage(new AggregateException(new OutOfMemoryException(), new BundleFormatException("a"))), "from the threads that pack");
            Expect.True(!BundleChecker.IsDamage(new AggregateException(new OutOfMemoryException(), new InvalidOperationException())), "a fault of ours");
        }

        // ---- names

        [Test]
        public void NewNames_AtEveryRun_InsideAndOut()
        {
            TestFile first = File();
            first.References.Add("archive:/" + TestBundle.Id + "/" + TestBundle.Id + ".sharedAssets");
            first.AddGameObject(Root, first.AddComponent(4, Root));
            TestFile second = new TestFile(TestBundle.Id + ".sharedAssets");
            second.AddGameObject(Child, second.AddComponent(4, Child));
            byte[] bundle = TestBundle.Pack(9, true, false, (first.Name, first.Build()), (second.Name, second.Build()));
            uint crc = TestBundle.CrcOf(bundle);
            HashSet<string> names = new HashSet<string>();
            for (int run = 0; run < 3; run++)
            {
                BundleCheckResult result = BundleChecker.Check((byte[])bundle.Clone(), crc, Policy());
                Expect.Equal(BundleVerdict.Rewritten, result.Verdict, result.Summary());
                Expect.Equal(TestBundle.CrcOf(result.Bytes), result.Crc);
                using Reading reading = new Reading(result.Bytes);
                string name = reading.Archive.Files[0].Name;
                Expect.True(names.Add(name) && name != TestBundle.Id && name.Length == TestBundle.Id.Length, name);
                Expect.Equal(name + ".sharedAssets", reading.Archive.Files[1].Name);
                Expect.Equal("archive:/" + name + "/" + name + ".sharedAssets", reading.Files[0].References[0].Path);
                Expect.True(!reading.Holds("0123456789abcdef"), "the old name is nowhere");
            }
        }

        [Test]
        public void Names_ThatScenesAreFoundByStay()
        {
            TestFile file = new TestFile("BuildPlayer-Shop");
            file.AddGameObject(Root, file.AddComponent(4, Root));
            byte[] bundle = TestBundle.Pack(9, true, false, (file.Name, file.Build()));
            BundleCheckResult result = BundleChecker.Check(bundle, 0, Policy());
            Expect.Equal(BundleVerdict.Clean, result.Verdict, result.Summary());
        }

        // ---- form

        [Test]
        public void CleanBundles_ComeBackAsTheyAre()
        {
            BundleCheckPolicy policy = Policy();
            policy.NewFileNames = false;
            for (int version = 6; version <= 9; version++)
            {
                foreach (bool lz4 in new[] { false, true })
                {
                    TestFile file = File();
                    file.AddGameObject(Root, file.AddComponent(4, Root));
                    byte[] bundle = TestBundle.Pack(file, version, lz4), copy = (byte[])bundle.Clone();
                    BundleCheckResult result = BundleChecker.Check(bundle, 5, policy);
                    Expect.True(result.Verdict == BundleVerdict.Clean && ReferenceEquals(result.Bytes, bundle) && result.Crc == 5 && copy.AsSpan().SequenceEqual(bundle), "version " + version + ": " + result.Summary());
                }
            }
        }

        [Test]
        public void EveryArchiveForm_IsRewrittenAlike()
        {
            for (int version = 6; version <= 9; version++)
            {
                foreach (bool lz4 in new[] { false, true })
                {
                    foreach (bool atEnd in new[] { false, true })
                    {
                        TestFile file = File();
                        long listener = file.AddComponent(81, Root);
                        file.AddGameObject(Root, file.AddComponent(4, Root), listener);
                        byte[] bundle = TestBundle.Pack(version, lz4, atEnd, (file.Name, file.Build()));
                        BundleCheckResult result = BundleChecker.Check(bundle, TestBundle.CrcOf(bundle), Policy());
                        Expect.Equal(BundleVerdict.Rewritten, result.Verdict, "version " + version + ": " + result.Summary());
                        Expect.Equal(TestBundle.CrcOf(result.Bytes), result.Crc, "version " + version);
                        using Reading reading = new Reading(result.Bytes);
                        Expect.True(!reading.Has(listener) && reading.Archive.Version == version, "version " + version);
                    }
                }
            }
        }

        [Test]
        public void RoomAfterTheBundle_SavesASecondArray()
        {
            Random random = new Random(8);
            byte[] noise = new byte[60000];
            random.NextBytes(noise);
            BundleCheckPolicy policy = Policy();
            policy.NewFileNames = false;
            for (int version = 6; version <= 9; version++)
            {
                foreach (bool lz4 in new[] { false, true })
                {
                    foreach (bool atEnd in new[] { false, true })
                    {
                        TestFile file = File();
                        List<long> components = new List<long> { file.AddComponent(4, Root) };
                        for (int index = 0; index < 900; index++)
                        {
                            components.Add(file.AddComponent(index % 9 == 0 ? 81 : 20, Root));
                        }
                        file.AddGameObject(Root, components.ToArray());
                        byte[] bundle = TestBundle.Pack(version, lz4, atEnd, ("before.resS", noise), (file.Name, file.Build()), ("after.resS", noise)), roomy = new byte[bundle.Length + BundleChecker.RoomFor(bundle.Length)];
                        uint crc = TestBundle.CrcOf(bundle);
                        random.NextBytes(roomy);
                        bundle.CopyTo(roomy, 0);
                        BundleCheckResult tight = BundleChecker.Check((byte[])bundle.Clone(), crc, policy), result = BundleChecker.Check(roomy, bundle.Length, crc, policy);
                        Expect.True(result.Verdict == BundleVerdict.Rewritten && ReferenceEquals(result.Bytes, roomy), "version " + version + ": " + result.Summary());
                        Expect.Equal(tight.Crc, result.Crc);
                        using Reading first = new Reading(tight.Bytes), second = new Reading(roomy);
                        byte[] left = new byte[first.Archive.Total], right = new byte[second.Archive.Total];
                        first.Archive.Read(0, left);
                        second.Archive.Read(0, right);
                        Expect.True(left.AsSpan().SequenceEqual(right), "the same data, version " + version);
                    }
                }
            }
        }

        [Test]
        public void ASecondRun_FindsNothing()
        {
            TestFile file = File();
            long listener = file.AddComponent(81, Root);
            file.AddGameObject(Root, file.AddComponent(4, Root), listener);
            BundleCheckResult first = Check(file);
            BundleCheckPolicy policy = Policy();
            policy.NewFileNames = false;
            Expect.Equal(BundleVerdict.Clean, BundleChecker.Check(first.Bytes, first.Crc, policy).Verdict);
        }

        [Test]
        public void Refuses_FormsThatCannotBeRead()
        {
            TestFile file = File();
            file.TypeTrees = false;
            file.AddGameObject(Root, file.AddComponent(4, Root));
            byte[] bundle = TestBundle.Pack(file);
            BundleCheckPolicy policy = Policy();
            Refused(BundleChecker.Check(bundle, 1, policy));
            Expect.True(BundleChecker.Check(bundle, 1, policy).Reason.Contains("DisableWriteTypeTree"), "says which option");
            foreach (byte[] unknown in new[] { TestBundle.Pack(File27(), 9), TestBundle.Pack(File27(), 10), new byte[64], Array.Empty<byte>() })
            {
                Refused(BundleChecker.Check(unknown, 1, policy));
            }
        }

        private static TestFile File27()
        {
            TestFile file = File(27);
            file.AddGameObject(Root, file.AddComponent(4, Root));
            return file;
        }

        [Test]
        public void Refuses_AWrongChecksum_WhenAsked()
        {
            TestFile file = File();
            file.AddGameObject(Root, file.AddComponent(4, Root), file.AddComponent(81, Root));
            byte[] bundle = TestBundle.Pack(file);
            uint crc = TestBundle.CrcOf(bundle);
            BundleCheckPolicy policy = Policy();
            // Without the comparison here the engine still sees the difference: the result keeps it.
            BundleCheckResult result = BundleChecker.Check((byte[])bundle.Clone(), crc ^ 2, policy);
            Expect.Equal(TestBundle.CrcOf(result.Bytes) ^ 2, result.Crc);
            policy.VerifyCrc = true;
            Refused(BundleChecker.Check((byte[])bundle.Clone(), crc ^ 2, policy));
            Expect.Equal(BundleVerdict.Rewritten, BundleChecker.Check((byte[])bundle.Clone(), crc, policy).Verdict);
        }

        [Test]
        public void EmptyAllowlist_IsAnError()
        {
            Expect.Throws<ArgumentException>(() => new BundleCheckPolicy(Array.Empty<string>()));
            Expect.Throws<ArgumentNullException>(() => new BundleCheckPolicy(null));
        }

        [Test]
        public void ThreadCounts_GiveTheSameResult()
        {
            TestFile file = File();
            List<long> components = new List<long> { file.AddComponent(4, Root) };
            for (int index = 0; index < 4000; index++)
            {
                components.Add(file.AddComponent(81, Root));
            }
            file.AddGameObject(Root, components.ToArray());
            byte[] first = null;
            foreach (int threads in new[] { 1, 2, 8 })
            {
                BundleCheckPolicy policy = Policy();
                policy.Threads = threads;
                policy.NewFileNames = false;
                byte[] bytes = Check(file, policy).Bytes;
                first ??= bytes;
                Expect.True(first.AsSpan().SequenceEqual(bytes), threads + " threads");
            }
        }

        [Test]
        public void Refuses_ObjectsThatDoNotFitTheirType()
        {
            foreach (int more in new[] { -4, -1, 4, 400 })
            {
                TestFile file = File();
                TestFile.TypeEntry door = file.AddScript(Allowed, Field.Event("opened"));
                byte[] data = file.ScriptHead(door, Root).Int(1).Call(0, "Close").ToArray();
                Array.Resize(ref data, data.Length + more);
                file.AddGameObject(Root, file.Add(door, new Values().Raw(data)));
                Refused(Check(file));
            }
            foreach (int count in new[] { -1, 2, 1000000, int.MaxValue })
            {
                TestFile file = File();
                TestFile.TypeEntry door = file.AddScript(Allowed, Field.Event("opened"));
                file.AddGameObject(Root, file.Add(door, file.ScriptHead(door, Root).Int(count).Call(0, "Close")));
                Refused(Check(file));
            }
        }

        [Test]
        public void Damage_IsRefusedOrLeavesABundleThatIsCleanAfterwards()
        {
            TestFile file = File();
            TestFile.TypeEntry door = file.AddScript(Allowed, Field.Event("opened")), drill = file.AddScript(Unlisted, Field.Int("n"));
            long id = file.NewId(), removed = file.Add(drill, file.ScriptHead(drill, Root).Int(1));
            file.Add(door, file.ScriptHead(door, Root).Int(2).Call(removed, "Start").Call(id, "Close"), id);
            file.AddGameObject(Root, file.AddComponent(4, Root), id, removed);
            Random random = new Random(11);
            BundleCheckPolicy again = Policy();
            again.NewFileNames = false;
            int refused = 0;
            for (int version = 7; version <= 9; version += 2)
            {
                byte[] raw = TestBundle.Pack(file, version, false), packed = TestBundle.Pack(file, version);
                for (int run = 0; run < 3000; run++)
                {
                    byte[] bundle = (byte[])(run % 2 == 0 ? raw : packed).Clone();
                    if (run % 5 == 4)
                    {
                        Array.Resize(ref bundle, random.Next(bundle.Length));
                    }
                    else
                    {
                        for (int change = random.Next(1, 5); change > 0; change--)
                        {
                            bundle[random.Next(bundle.Length)] = random.Next(3) == 0 ? (byte)255 : (byte)random.Next(256);
                        }
                    }
                    BundleCheckResult result = BundleChecker.Check(bundle, 0, Policy());
                    if (result.Verdict == BundleVerdict.Refused)
                    {
                        refused++;
                        continue;
                    }
                    BundleCheckResult second = BundleChecker.Check(result.Bytes, 0, again);
                    Expect.Equal(BundleVerdict.Clean, second.Verdict, "run " + run + ": " + result.Summary() + " / " + second.Summary());
                }
            }
            Expect.True(refused > 1000, refused + " refused");
        }
    }
}

// SPDX-License-Identifier: AGPL-3.0-only
using ShiftAtMidnight.VRMAvatarMod;
using ShiftAtMidnight.VRMAvatarMod.Models;
using ShiftAtMidnight.VRMAvatarMod.Networking;
using ShiftAtMidnight.VRMAvatarMod.Vrm;
using System.Numerics;

var directory = Path.Combine(Path.GetTempPath(), "ShiftAtMidnight.VRMAvatarMod.Tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
int count = 0;
void Require(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    count++;
}
void Reject(Action action, string name)
{
    try { action(); }
    catch (Exception e) when (e is InvalidDataException or IOException or OverflowException or ArgumentException)
    { count++; return; }
    throw new Exception("Accepted invalid " + name);
}

try
{
    ShiftAtMidnight.VRMAvatarMod.UI.WardrobeInputTests.Run(Require);
    Require(ModInfo.Title == "ShiftAtMidnight-VRMAvatarMod" && ModInfo.Id == "shiftatmidnight.vrmavatarmod",
        "project name and BepInEx plugin ID");
    Require(ModInfo.PreferencesFile == "shiftatmidnight.vrmavatarmod.json", "preferences file");
    Require(ModInfo.LobbyKey == "shiftatmidnight.vrmavatarmod.model", "lobby key");
    var versions = Compatibility.Describe("2.0.0", () => "99.4.1", () => "6000.0.69f1", () => "6.0.0-be.788");
    Require(versions == "[Compatibility] Mod=2.0.0 Game=99.4.1 Unity=6000.0.69f1 BepInEx=6.0.0-be.788",
        "unlisted games retain their reported version");
    var unknown = Compatibility.Describe("2.0.0", () => throw new MissingMethodException(), () => "6.1", () => null);
    Require(unknown == "[Compatibility] Mod=2.0.0 Game=unknown Unity=6.1 BepInEx=unknown",
        "failed version probes stay independent");
    Require(Compatibility.Describe("1", () => "1\n2", () => "", () => "6").Contains("Game=unknown Unity=unknown"),
        "diagnostics stay on one line");
    var transient = new FeatureGuard();
    int attempts = 0;
    transient.Run(() => throw new TimeoutException(), _ => attempts++);
    transient.Run(() => attempts++, _ => throw new Exception("unexpected retry failure"));
    Require(attempts == 2 && !transient.Disabled, "retry after transient failure");
    Require(!FeatureGuard.MissingBinding(new InvalidDataException("Missing PlayerJumpsuit")),
        "a single bad skeleton does not disable other players");
    Require(FeatureGuard.MissingBinding(new MissingMethodException()) &&
        FeatureGuard.MissingBinding(new TypeLoadException()), "recognize incompatible managed bindings");
    string modelId = "studio.test";
    bool LocalOnly(string id) => id == modelId;
    foreach (var value in new[] { "a.b", "1.v-2", "org.studio.night-clerk", "a." + new string('b', 94) })
        Require(ModelChecks.IsModelId(value) && Identity.Decode(value) == value, "valid model ID");
    string missing = "team.absent", other = "team.relay";
    var prefs = new Selections { Mine = modelId, Default = modelId, Players = { { 2, other }, { 3, "" } } };
    bool Available(string s) => s == modelId || s == other;
    Require(prefs.Resolve(2, modelId, Available) == modelId, "exact beats personal");
    Require(prefs.Resolve(2, missing, Available) == other, "personal override");
    Require(prefs.Resolve(3, missing, Available) == "", "explicit stock beats global");
    Require(prefs.Resolve(4, missing, Available) == modelId, "default");
    Require(prefs.Resolve(2, missing, LocalOnly) == "", "missing override");
    foreach (var invalid in new string[] { null, "", "-", "../model.vrm", "a.b/c", "bad..name", "a.-b", "a.b-",
        ".end", "start.", "UPPER.case", "a_b.c", "a.b\n", "a.中", "a. b", "a.b\0", "label", new('z', 64), "a." + new string('b', 95) })
    {
        Require(prefs.Resolve(2, invalid, Available) == "" && Identity.Decode(invalid) == "", "invalid choices keep original");
        Require(!ModelChecks.IsModelId(invalid), "invalid model id");
    }
    Require(Identity.Encode(prefs, _ => false) == Identity.Original, "locally missing model cannot be announced");
    Require(prefs.Unmatched(Available) == modelId, "unknown member uses global fallback");
    Require(prefs.Unmatched(_ => false) == "", "failed global model uses original");
    Require(new Selections().Unmatched(Available) == "", "empty global model uses original");
    Require(prefs.Resolve(0, missing, Available) == "", "unverified peer");
    string settings = Path.Combine(directory, "preferences.json");
    Require(prefs.Pet == "", "original pet by default");
    prefs.Pet = other;
    prefs.DefaultPet = modelId;
    prefs.PetOverrides[2] = modelId;
    Require(prefs.Rat == "" && prefs.Cockroach == "", "creatures default to original");
    prefs.Rat = "invalid id";
    Reject(() => prefs.Save(settings), "invalid rat model ID");
    Require(prefs.RatDeath == Creature.FollowLiving, "rat remains follow by default");
    prefs.RatDeath = modelId;
    prefs.Rat = other;
    Require(prefs.RoachDeath == Creature.FollowLiving && RoachPrint.Model(prefs.RoachDeath, modelId) == modelId,
        "roach death follows living model");
    prefs.RoachDeath = "bad id";
    Reject(() => prefs.Save(settings), "invalid roach print ID");
    prefs.RoachDeath = other;
    prefs.Cockroach = modelId;
    prefs.Save(settings);
    Require(prefs.AutoBlink && prefs.LipSync, "expressions enabled by default");
    prefs.AutoBlink = prefs.LipSync = false;
    prefs.Save(settings);
    var loaded = Selections.Load(settings);
    Require(loaded.RoachDeath == other && RoachPrint.Model(loaded.RoachDeath, modelId) == other &&
        RoachPrint.Model("", modelId) == "", "independent roach print choice");
    var printSides = Enumerable.Range(1, 30000).Select(i => RoachPrint.Side((uint)i)).ToArray();
    int frontCount = printSides.Count(side => side == PrintSide.Front);
    Require(Math.Abs(frontCount - 10000) < 300 && printSides.Count(side => side == PrintSide.Back) == 30000 - frontCount,
        "one third front and two thirds back");
    Require(printSides.SequenceEqual(Enumerable.Range(1, 30000).Reverse()
        .Select(i => RoachPrint.Side((uint)i)).Reverse()), "same side across clients and scan order");
    Require(RoachPrint.IsSpill("InsectBloodSpill") && RoachPrint.IsSpill("InsectBloodSpill(Clone)") &&
        !RoachPrint.IsSpill("BloodSpill") && !RoachPrint.IsSpill("VomitSpill(Clone)") &&
        !RoachPrint.IsSpill("TemporaryInsectBloodSpill"), "only insect decals");
    {
        byte[] dark = { 0,0,0,255, 0,0,0,255, 255,255,255,255, 100,50,0,255 };
        byte[] light = { 255,255,255,255, 0,0,0,255, 255,255,255,255, 227,177,127,255 };
        Require(RoachPrint.Cutout(dark, light) == 3 && dark[3] == 0 && dark[7] == 255 && dark[11] == 255 &&
            dark[15] == 128 && dark[12] == 199, "transparent print preserves opaque black, white and translucent edges");
        Reject(() => RoachPrint.Cutout(dark, new byte[2]), "mismatched print buffers");
        var padded = new byte[8 * 8 * 4];
        Reject(() => RoachPrint.Coverage(padded, 8), "empty print");
        padded[(1 * 8 + 2) * 4 + 3] = padded[(6 * 8 + 5) * 4 + 3] = 255;
        var coverage = RoachPrint.Coverage(padded, 8);
        Require(coverage == (.5f, .75f), "exclude transparent margins");
        foreach (float rigScale in new[] { .05f, .1f, .2f })
        {
            // A 1.4 m mesh at 1:20 must still cover 7 cm at the minimum setting.
            float live = 1.4f * rigScale;
            foreach (float parent in new[] { .25f, 1f, 3.5f })
            {
                float projected = RoachPrint.ProjectorLength(live, coverage.Length, parent, 1);
                Require(Math.Abs(projected * coverage.Length * parent - live) < .000001f,
                    "miniature roach retains world length at minimum size");
            }
        }
        Require(!RoachPrint.TryMultiplier(0, 1, 3.5f, out _) &&
            !RoachPrint.TryMultiplier(float.NaN, 1, 3.5f, out _) &&
            !RoachPrint.TryMultiplier(.9f, 1, 1, out _), "wait for a valid native spill roll");
        Require(RoachPrint.TryMultiplier(1.8f, 2, 4, out float alternate) &&
            Math.Abs(alternate - 2) < .00001f, "honor native spill range");
        float previousFactor = 0;
        for (int sample = 0; sample <= 100; sample++)
        {
            float roll = 1f + sample * .025f;
            float target = roll * .6f;
            Require(RoachPrint.TryMultiplier(target, 1, 3.5f, out float factor) &&
                Math.Abs(factor - (1 + sample * .02f)) < .00001f && factor > previousFactor,
                "native target maps monotonically through the full print range");
            previousFactor = factor;
            float width = RoachPrint.ProjectorLength(.12f, coverage.Width, .35f, factor) * coverage.Width * .35f;
            float length = RoachPrint.ProjectorLength(.27f, coverage.Length, -3.5f, factor) * coverage.Length * 3.5f;
            float area = width * length / (.12f * .27f);
            Require(Math.Abs(width / .12f - factor) < .00001f && Math.Abs(length / .27f - factor) < .00001f &&
                area >= .99999f && area <= 9.00001f, "world-space print area and aspect");
        }
    }
    Require(loaded.RatDeath == modelId && loaded.Rat == other && loaded.Cockroach == modelId, "independent creature preferences");
    foreach (var (node, parent, root, expected) in new[]
    {
        ("Rat_prefab", "GFXHolder", "Rat", CreatureForm.GroundRat),
        ("Rat_prefab", "GFXHolder", "Rat(Clone)", CreatureForm.GroundRat),
        ("Rat_prefab", "GFXHolder", "ThrownRat(Clone)", CreatureForm.Thrown),
        ("Rat_prefab", "Rat", "SwayObjectHolders", CreatureForm.FirstPerson),
        ("Rat", "RatParent", "OBJECTS", CreatureForm.ThirdPerson),
        ("giant_cockroach", "GFXHolder", "Cockroach(Clone)", CreatureForm.Cockroach)
    })
    {
        Require(Creature.Identify(node, parent, root) == expected, "creature hierarchy " + root);
        Require(CreatureChoices.Local(loaded, _ => true).For(expected) == (expected == CreatureForm.Cockroach ? modelId : other),
            "correct local model for " + expected);
    }
    Require(Creature.Identify("Rat_prefab", "GFXHolder", "Cockroach") == null &&
        Creature.Identify("Rat", "RatParent", "Display") == null, "ignore unrelated meshes");
    Require(Creature.Interval(1) == 0 && Creature.Interval(36) == .05f && Creature.Interval(144) == .1f,
        "distant creature animation rates");
    var bent = CreaturePose.Solve(-Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX, 1, 1);
    Require(bent.Joint.Z > 0 && bent.End == -Vector3.UnitY, "source bend and paw target");
    var mirrored = CreaturePose.Solve(-Vector3.UnitY, -Vector3.UnitZ, Vector3.UnitX, 1, 1);
    Require(mirrored.Joint.Z == -bent.Joint.Z, "mirrored limb bends");
    var folded = CreaturePose.Solve(Vector3.Zero, Vector3.Zero, Vector3.UnitY, .4f, .2f);
    Require(Math.Abs(folded.End.Length() - .2f) < .0001f, "folded leg respects minimum reach");
    Reject(() => CreaturePose.Solve(Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ, 0, 1), "degenerate limb");
    Require(MathF.Abs(CreaturePose.HeldScale(.1f, .1f, .1f, .4f) - .75f) < .0001f,
        "held scale aligns the two torso spans");
    Reject(() => CreaturePose.HeldScale(.1f, .1f, .1f, 0), "invalid avatar torso");
    Require(loaded.Pet == other && loaded.Mine == modelId, "pet appearance is independent");
    Require(loaded.DefaultPet == modelId && loaded.PetOverrides[2] == modelId && loaded.Players[2] == other,
        "pet and player fallback settings persist separately");
    foreach (var height in new[] { .45f, .95f, .001f })
    foreach (var floor in new[] { -3f, 0f, 2.5f })
    {
        float hip = floor - height * .3f;
        float lowest = Math.Min(PetGround.Support(BoneSlot.Hips, hip, height),
            PetGround.Support(BoneSlot.Head, hip - height * .1f, height));
        float rise = PetGround.Offset(floor, lowest, 1);
        Require(hip + rise > floor && Math.Abs(lowest + rise - floor) < .00001f, "downed pet stays above floor");
        Require(PetGround.Offset(floor, lowest, 0) == 0 && PetGround.Offset(floor, lowest, .5f) == rise * .5f,
            "pet rescue releases ground correction");
        Require(PetGround.Offset(floor, floor + height, 1) < 0, "floating pet settles");
    }
    const string motionKey = "CQMHV.ShiftAtMidnight.PetMotion";
    Require(PetAction.Read(42) == default && PetAction.Read(42).Size == 1, "standalone pet");
    AppDomain.CurrentDomain.SetData(motionKey, new Func<int, (float, float, bool, float)>(id => id switch
    {
        42 => (-.45f, 30f, false, 0f),
        43 => (1f, 0f, false, 0f),
        44 => (0f, 0f, true, .75f),
        _ => default
    }));
    try
    {
        var pounce = new PetPounce();
        var prep = pounce.Step(PetAction.Read(42));
        Require(prep.Crouch == 1 && prep.Forward < 0 && prep.Lift < 0 && PetAction.Read(42).Turn == 30, "pet crouch");
        var airborne = pounce.Step(new(.6f, 0, false, 0));
        var hit = pounce.Step(PetAction.Read(43));
        Require(airborne.Lift > 0 && hit.Lift > airborne.Lift && hit.Forward > airborne.Forward && hit.Reach == 1, "pet pounce");
        var landing = pounce.Step(new(.6f, 0, false, 0));
        Require(landing.Lift < 0 && landing.Crouch > 0 && landing.Forward < hit.Forward, "pet landing");
        Require(pounce.Step(default) == default, "pet recovery");
        Require(pounce.Step(new(1, 0, true, 0)) == default && pounce.Step(new(1, 0, false, .2f)) == default, "pet interrupted");
        Require(PetAction.Read(44) is { Down: true, Size: .25f }, "pet death");
        Require(PetAction.Read(45) == default, "unrelated pet");
    }
    finally { AppDomain.CurrentDomain.SetData(motionKey, null); }
    Require(PetAction.Read(42) == default, "combat unloaded");
    var petMotion = new PetMotion();
    petMotion.Step(0, .6f, .02f, false);
    Require(petMotion.Swing == 0 && petMotion.Eat == 0, "idle pet");
    for (int i = 0; i < 12; i++) petMotion.Step(.012f, .6f, .02f, false);
    Require(petMotion.Swing > .8f, "walking pet");
    petMotion.Step(3, .6f, .02f, false);
    Require(petMotion.Swing == 0, "pet teleport resets stride");
    for (int i = 0; i < 50; i++) petMotion.Step(0, .6f, .02f, true);
    Require(petMotion.Eat > .99f && petMotion.Nod > 15, "pet eating pose");
    for (int i = 0; i < 50; i++) petMotion.Step(0, .6f, .02f, false);
    Require(petMotion.Eat < .01f, "pet returns to idle");
    Require(!loaded.AutoBlink && !loaded.LipSync, "expression toggles persist");
    var face = new FaceMotion();
    float peak = 0;
    for (int frame = 0; frame < 250; frame++)
    {
        face.Step(1f / 60, true, default);
        peak = Math.Max(peak, face.Weight(Preset.Blink, false));
    }
    Require(peak == 1, "automatic blink reaches full closure");
    face.Step(.1f, false, VoiceSample.FromLevel(.1f));
    Require(face.Weight(Preset.Blink, false) == 0 && face.Weight(Preset.Aa, true) == 1, "separate face controls");
    for (int frame = 0; frame < 10; frame++) face.Step(.1f, false, default);
    Require(face.Weight(Preset.Aa, false) == 0, "silent mouth");
    var bins = new float[512];
    Require(VoiceSample.FromSpectrum(bins, 48000).Level == 0, "silent spectrum");
    bins[5] = .05f;
    Require(VoiceSample.FromSpectrum(bins, 48000) == new VoiceSample(1, Preset.Ou), "low band vowel");
    Require(loaded.Mine == modelId && loaded.Players[3] == "", "preferences survive atomic replace");
    Require(HandPose.Held(false, false) == (false, false), "empty hands");
    Require(HandPose.Held(true, false) == (false, true), "right hand holds one item");
    Require(HandPose.Held(false, true) == (true, true), "two-handed hold");
    float half = HandPose.Blend(0, true, .05f);
    Require(half is > 0 and < 1 && HandPose.Blend(half, false, .05f) < half, "smooth grip and release");
    Require(MathF.Abs(HandPose.Blend(half, true, .05f) - HandPose.Blend(0, true, .1f)) < .00001f,
        "frame rate independent grip");
    foreach (bool left in new[] { false, true })
    {
        var hand = left ? BoneSlot.LeftHand : BoneSlot.RightHand;
        var index = left ? BoneSlot.LeftHandIndex1 : BoneSlot.RightHandIndex1;
        var pinky = left ? BoneSlot.LeftHandPinky1 : BoneSlot.RightHandPinky1;
        var points = new Dictionary<BoneSlot, Vector3> { [hand] = Vector3.Zero };
        Require(new HandPose(points, left).Fingers.Count == 0, "hand without optional fingers");
        var direction = (left ? -1 : 1) * Vector3.UnitX;
        points[index] = direction + .3f * Vector3.UnitZ;
        points[pinky] = direction - .3f * Vector3.UnitZ;
        var pose = new HandPose(points, left);
        Require(pose.Fingers.Count == 2 && pose.Palm.Y < -.99f, "mirrored palm normal");
        foreach (var finger in pose.Fingers)
        {
            var rotation = Quaternion.CreateFromAxisAngle(finger.Axis, finger.Closed * MathF.PI / 180f);
            Require(Vector3.Transform(direction, rotation).Y < -.7f, "finger bends into palm");
        }
    }
    Require(Locomotion.FromMovement(.02f, 3, 6, false) == default, "ignore idle drift");
    Require(Locomotion.FromMovement(3, 3, 6, false) == new Locomotion(true, false, false, false), "walking only");
    Require(Locomotion.FromMovement(6, 3, 6, false) == new Locomotion(false, true, false, false), "running only");
    Require(Locomotion.FromMovement(6, 3, 6, true) == new Locomotion(true, false, true, false), "crouch excludes running");
    Require(Locomotion.FromMovement(0, 3, 6, true) == new Locomotion(false, false, true, false), "stationary crouch");
    foreach (float speed in new[] { 0f, 3f, 6f })
    {
        var ground = Locomotion.FromMovement(speed, 3, 6, false);
        Require(ground.ForFrame(false) == new Locomotion(false, false, false, true), "air overrides gait");
        Require(ground.ForFrame(true) == ground, "landing restores gait immediately");
    }
    var camera = loaded.Camera;
    Require(camera.Mode == ViewMode.First && !camera.Remember, "first-person startup");
    camera.Cycle();
    Require(camera.Mode == ViewMode.Rear, "rear view");
    loaded.Save(settings);
    Require(camera.Mode == ViewMode.Rear && Selections.Load(settings).Camera.Mode == ViewMode.First,
        "saving does not reset live view or remember it without opt-in");
    camera.Cycle();
    camera.Remember = true;
    camera.Distance = 3.4f;
    camera.Shoulder = -.3f;
    camera.Height = .2f;
    loaded.Save(settings);
    var saved = Selections.Load(settings).Camera;
    Require(saved.Mode == ViewMode.Front && saved.Distance == 3.4f && saved.Shoulder == -.3f && saved.Height == .2f,
        "remember front view and position");
    camera.Cycle();
    Require(camera.Mode == ViewMode.First, "return to first person");
    camera.Distance = -1;
    camera.Height = 4;
    camera.Shoulder = -2;
    Require(camera.Distance == 1.2f && camera.Height == .8f && camera.Shoulder == -.8f, "safe camera bounds");
    camera.Reset();
    Require(camera.Distance == CameraSettings.DefaultDistance && camera.Height == 0 && camera.Shoulder == 0, "reset offsets");
    Require(CameraSettings.Clearance(4, .2f, .01f) == .2f, "immediate camera collision response");
    Require(CameraSettings.Clearance(1, 3, .05f) is > 1 and < 3, "smooth return from collision");
    Require(CameraSettings.Pitch(80, false) == 65 && CameraSettings.Pitch(-80, false) == -55 &&
        CameraSettings.Pitch(80, true) == 8, "limit pitch and frame front view");
    Require(Identity.Encode(loaded, LocalOnly) == Identity.Encode(prefs, LocalOnly), "camera settings stay local");

    var room = new FakeRoom();
    var sync = new Sync();
    room.Values[2] = "7:" + missing;
    room.Values[3] = "3:" + modelId;
    sync.Tick(room, prefs, LocalOnly, 0);
    Require(sync.Connected && room.Writes.SequenceEqual(new[] { "0:" + modelId }), "publish own slot and model ID");
    Require(sync.Remote.Count == 2 && sync.Remote[3] == modelId, "snapshot on join");
    Require(sync.TryMember(7, out var user) && user == 2 && !sync.TryMember(0, out _), "nonsequential player mapping");
    room.Values[3] = "7:" + modelId;
    sync.Tick(room, prefs, LocalOnly, 0.1);
    Require(!sync.TryMember(7, out _), "ambiguous player");
    foreach (var invalidClaim in new[] { "00:a.b", "0:a.b", "-1:a.b", "3:../x", "3:", "3:3:a.b", "a.b", "2147483648:a.b" })
    {
        room.Values[3] = invalidClaim;
        sync.Tick(room, prefs, LocalOnly, 0.2);
        Require(sync.Remote[3] == "" && !sync.TryMember(3, out _) && sync.TryMember(7, out _), "invalid slot announcement");
    }
    sync.Tick(room, prefs, LocalOnly, 1);
    Require(room.Writes.Count == 1, "do not flood lobby");
    room.Values[1] = "";
    sync.Tick(room, prefs, LocalOnly, 2);
    Require(room.Writes.Count == 1, "retry delay");
    sync.Tick(room, prefs, LocalOnly, 6);
    Require(room.Writes.Count == 2, "eventual republish");
    room.Values.Remove(2);
    room.Values[3] = "../bad";
    prefs.Share = false;
    sync.Tick(room, prefs, LocalOnly, 7);
    Require(!sync.Remote.ContainsKey(2) && sync.Remote[3] == "" && room.Writes.Last() == "-", "leave and opt out");
    room.Values.Remove(1);
    sync.Tick(room, prefs, LocalOnly, 8);
    Require(!sync.Connected && sync.Remote.Count == 0, "no membership");
    room.Values[1] = "";
    room.Values[5] = "4:" + other;
    room.Lobby = 3;
    prefs.Share = true;
    sync.Tick(room, prefs, LocalOnly, 9);
    Require(sync.Remote[5] == other && room.Writes.Last() == "0:" + modelId, "new lobby");
    var lobbyGuard = new FeatureGuard();
    var playerGuard = new FeatureGuard();
    int failures = 0, renders = 0;
    lobbyGuard.Run(() => throw new TypeInitializationException("SteamRoom", new MissingFieldException()),
        _ => { sync.Leave(); failures++; });
    lobbyGuard.Run(() => sync.Tick(room, prefs, LocalOnly, 10), _ => failures++);
    playerGuard.Run(() => renders++, _ => throw new Exception("unrelated feature failed"));
    Require(lobbyGuard.Disabled && failures == 1 && !sync.Connected && !sync.TryMember(4, out _),
        "missing lobby API clears mappings and stops polling");
    Require(renders == 1 && !playerGuard.Disabled, "lobby failure leaves player updates available");
    sync.Tick(room, prefs, LocalOnly, 10);
    sync.Tick(null, prefs, LocalOnly, 10);
    Require(!sync.Connected && sync.Remote.Count == 0, "scene disconnect clears peers");
    // Two independent clients see the same lobby values but keep separate local libraries and choices.
    var alice = new FakeRoom();
    alice.Values[2] = "";
    var bob = new FakeRoom { Self = 2, Values = alice.Values, Pets = alice.Pets, Creatures = alice.Creatures };
    var a = new Sync();
    var b = new Sync();
    var aliceChoice = new Selections { Mine = "studio.day", Default = "studio.day" };
    var bobChoice = new Selections { Mine = "studio.night", Default = "studio.night", Players = { { 1, "local.guest" } } };
    var aFiles = new HashSet<string> { "studio.day", "studio.night" };
    var bFiles = new HashSet<string> { "studio.night", "local.guest" };
    string AliceSees() => aliceChoice.Resolve(2, a.Remote[2], aFiles.Contains);
    string BobSees() => bobChoice.Resolve(1, b.Remote[1], bFiles.Contains);
    void Exchange(int now)
    {
        a.Tick(alice, aliceChoice, aFiles.Contains, now);
        b.Tick(bob, bobChoice, bFiles.Contains, now);
        a.Tick(alice, aliceChoice, aFiles.Contains, now);
    }
    Require(Creature.IsRat("Rat(Clone)") && Creature.IsRat("ThrownRat") &&
        !Creature.IsRat("BrowsingPerson 7") && !Creature.IsRat("Cockroach") &&
        Creature.IsRemains("FleshHead(Clone)") && !Creature.IsRemains("FleshTorso"), "rat spawn sources");
    {
        foreach (string suffix in new[] { "", "(Clone)" })
        {
            Require(Creature.SpawnedForm("Rat" + suffix) == CreatureForm.GroundRat &&
                !Creature.Held(CreatureForm.GroundRat), "claim dropped rat on spawn");
            Require(Creature.SpawnedForm("ThrownRat" + suffix) == CreatureForm.Thrown &&
                !Creature.Held(CreatureForm.Thrown), "claim thrown rat on spawn");
            Require(Creature.SpawnedForm("FleshHead" + suffix) == null &&
                Creature.SpawnedForm("Rat_prefab" + suffix) == null, "exclude remains and nested rat");
        }
        Require(Creature.Held(CreatureForm.FirstPerson) && Creature.Held(CreatureForm.ThirdPerson) &&
            !Creature.Held(CreatureForm.Cockroach), "prebind stowed held renderers only");
        foreach (string root in new[] { "Cockroach", "Cockroach(Clone)" })
        {
            Require(Creature.SpawnedForm(root) == CreatureForm.Cockroach && !Creature.IsRat(root) &&
                Creature.Identify(Creature.Node(CreatureForm.Cockroach), "GFXHolder", root) == CreatureForm.Cockroach &&
                Creature.Identify("Rat_prefab", "GFXHolder", root) == null, "roach spawn matches only roach mesh");
        }
        Require(ModelTransition.Visible("old", "new", true) == "old" &&
            ModelTransition.Visible("old", "new", false) == "new" &&
            ModelTransition.Visible("old", "", true) == "" &&
            ModelTransition.Visible("", "new", true) == "", "model load handoff");
        var pending = new CreatureReadiness();
        Require(pending.Retry(0, "bounds") && pending.Retry(.2, "axes") && pending.Error == null, "transient pose");
        Require(!pending.Retry(.5, "axes") && pending.Error == "axes", "persistent invalid pose");
        var secondCreature = new CreatureReadiness();
        secondCreature.Retry(1, "bounds");
        secondCreature.Retry(2, "bounds");
        pending.Reset();
        Require(!pending.Pending && pending.Error == null && secondCreature.Error == "bounds" &&
            pending.Retry(5, "axes") && pending.Pending, "isolated recovery");
    }
    {
        float height = Creature.Height(CreatureForm.GroundRat, .8f, .25f, .3f);
        Require(height == .42f && Creature.Height(CreatureForm.Thrown, .8f, .25f, .3f) == height,
            "ground and thrown rat height");
        var sizes = new Dictionary<uint, float>();
        string packet = RatRemains.Encode(Enumerable.Range(1, 140).Select(i => new RatRemains((uint)i, height)));
        RatRemains.Decode(packet, sizes);
        Require(packet.Length + 97 <= 1600 && sizes.Count == 128 && sizes[140] == height && !sizes.ContainsKey(12),
            "full remains packet preserves live scale");
        sizes.Clear();
        RatRemains.Decode("invalid", sizes);
        RatRemains.Decode(RatRemains.Encode(new RatRemains[] { new(1, float.NaN), new(2, 1), new(3, 0) }), sizes);
        Require(sizes.Count == 0, "reject invalid corpse heights");
        var owner = new FakeRoom();
        owner.Values[2] = "";
        var guest = new FakeRoom { Self = 2, Values = owner.Values, Remains = owner.Remains, Prints = owner.Prints, Monsters = owner.Monsters };
        var source = new Sync();
        var viewer = new Sync();
        var hostPrefs = new Selections();
        var personal = new Selections { ForestRake = "local.guest", Mutant = "local.guest", RatDeath = "local.guest", RoachDeath = "local.guest" };
        void CheckDrop(int now, string field, string expected)
        {
            hostPrefs.ForestRake = "studio.day";
            hostPrefs.BabyDoll = "studio.night";
            hostPrefs.Mutant = field == Creature.FollowLiving ? "" : field;
            hostPrefs.RatDeath = field;
            hostPrefs.RoachDeath = field;
            source.Tick(owner, hostPrefs, aFiles.Contains, now, remains: new RatRemains[] { new(25, .42f), new(0, .3f), new(25, .42f), new(30, .231f) });
            viewer.Tick(guest, personal, bFiles.Contains, now);
            var observed = viewer.Monsters(personal, bFiles.Contains);
            Require(observed.ForestRake == "local.guest" && observed.BabyDoll == (viewer.IgnoreHost ? "" : "studio.night"),
                "independent monster choices and local fallback");
            Require(observed.Mutant == (expected == Creature.FollowLiving ? "" : expected),
                "mutant host selection: " + field);
            Require(viewer.DeathChoice(personal, bFiles.Contains, true) == expected, "host roach print: " + field);
            Require(viewer.HostRemains.Count == 2 && viewer.HostRemains[25] == .42f && viewer.HostRemains[30] == .231f &&
                viewer.DeathChoice(personal, bFiles.Contains) == expected, "host rat remains: " + field);
        }
        CheckDrop(0, Creature.FollowLiving, Creature.FollowLiving);
        CheckDrop(1, "", "");
        CheckDrop(2, "studio.day", "local.guest");
        CheckDrop(3, "studio.night", "studio.night");
        viewer.ToggleIgnoreHost();
        CheckDrop(4, "studio.night", "local.guest");
        source.Tick(owner, hostPrefs, aFiles.Contains, 5);
        viewer.Tick(guest, personal, bFiles.Contains, 5);
        Require(viewer.HostRemains.Count == 0, "despawned rat remains removed");
        hostPrefs.Share = false;
        source.Tick(owner, hostPrefs, aFiles.Contains, 6, remains: new RatRemains[] { new(10, .42f) });
        viewer.Tick(guest, personal, bFiles.Contains, 6);
        Require(MonsterChoices.Decode("-:bad id:studio.night") == new MonsterChoices("", null, "studio.night") &&
            MonsterChoices.Decode("-:-") == default, "invalid monster fields");
        Require(viewer.HostMonsters == default && viewer.Monsters(personal, bFiles.Contains).Mutant == "local.guest",
            "private mutant choice");
        Require(viewer.HostRoachDeath == null, "private roach choice");
        Require(viewer.HostDeath == null && !viewer.HostRemains.Any(), "private settings and drops");
        viewer.Leave();
        Require(!viewer.IgnoreHost && !viewer.HostRemains.Any(), "rat remains reset on leave");
    }
    aliceChoice.Rat = "studio.night";
    bobChoice.Cockroach = "local.guest";
    Exchange(0);
    Require(!a.Guest && b.FollowingHost && !b.IgnoreHost && alice.Creatures.Count == 1 &&
        alice.Creatures[1] == "studio.night:-", "only owner shares creatures");
    Require(b.Creatures(bobChoice, bFiles.Contains) == new CreatureChoices("studio.night", ""),
        "host original overrides guest roach choice");
    b.ToggleIgnoreHost();
    Require(b.Creatures(bobChoice, bFiles.Contains) == new CreatureChoices("", "local.guest"),
        "ignore host uses local choices for both species");
    aliceChoice.Cockroach = "studio.night";
    Exchange(0);
    Require(b.IgnoreHost && b.HostCreatures.Cockroach == "studio.night", "stay opted out during host changes");
    b.ToggleIgnoreHost();
    Require(b.FollowingHost && b.Creatures(bobChoice, bFiles.Contains).Cockroach == "studio.night",
        "re-enable uses latest owner choice");
    b.ToggleIgnoreHost();
    b.Tick(null, bobChoice, bFiles.Contains, 0);
    Exchange(0);
    Require(b.FollowingHost && !b.IgnoreHost, "leaving and rejoining same lobby resets ignore");
    b.ToggleIgnoreHost();
    bob.Lobby++;
    Exchange(0);
    Require(b.FollowingHost, "switching lobbies resets ignore");
    bob.Lobby = alice.Lobby;
    bob.Owner = 2;
    Exchange(0);
    Require(!b.Guest && bob.Creatures[2] == "-:local.guest", "new owner advertises own choices");
    bob.Owner = 1;
    Exchange(0);
    Require(b.FollowingHost && bob.Creatures[2] == "-" && b.HostCreatures.Rat == "studio.night",
        "former owner withdraws and follows current owner");
    Require(CreatureChoices.Decode("bad:not:valid") == default &&
        CreatureChoices.Decode("../../bad:studio.day") == new CreatureChoices(null, "studio.day"),
        "untrusted creature IDs are validated");
    aliceChoice.Cockroach = "studio.day";
    Exchange(0);
    Require(b.Creatures(bobChoice, bFiles.Contains) == new CreatureChoices("studio.night", "local.guest"),
        "missing host roach uses personal selection without changing rat");
    Require(b.Creatures(bobChoice, _ => false) == CreatureChoices.Original,
        "both models unavailable uses originals");
    aliceChoice.Cockroach = "unavailable.host";
    Exchange(0);
    Require(b.HostCreatures.Cockroach == null && b.Creatures(bobChoice, bFiles.Contains).Cockroach == "local.guest",
        "missing file on host does not request an explicit original");
    aliceChoice.Cockroach = "studio.night";
    Exchange(0);
    Require(b.Creatures(bobChoice, bFiles.Contains).Cockroach == "studio.night" &&
        bobChoice.Cockroach == "local.guest", "available host model resumes without overwriting preferences");
    Require(AliceSees() == "studio.night" && BobSees() == "local.guest", "distinct libraries and personal fallback");
    Require(alice.Values[1] == "0:studio.day" && alice.Values[2] == "1:studio.night", "no fallback values on wire");
    bFiles.Add("studio.day");
    Exchange(1);
    Require(BobSees() == "studio.day", "new local file wins without an announcement change");
    bFiles.Remove("studio.day");
    bobChoice.Players.Remove(1);
    Exchange(2);
    Require(BobSees() == "studio.night", "other client inherits default");
    Require(alice.Writes.Count == 1 && bob.Writes.Count == 1, "local changes do not publish");
    aliceChoice.Share = false;
    Exchange(3);
    Require(alice.Creatures[1] == "-" && b.HostCreatures == default &&
        b.Creatures(bobChoice, bFiles.Contains) == new CreatureChoices("", "local.guest"),
        "host stops sharing creatures and guest personal choices apply");
    Require(BobSees() == "" && AliceSees() == "studio.night", "sharing off preserves incoming models");
    aliceChoice.Share = true;
    aliceChoice.Mine = "studio.night";
    Exchange(4);
    Require(BobSees() == "studio.night" && alice.Values[1] == "0:studio.night", "live change after opt-in");
    aFiles.Remove("studio.night");
    Exchange(5);
    Require(BobSees() == "" && AliceSees() == "studio.day", "removed local model withdraws own choice");
    Require(alice.Writes.SequenceEqual(new[] { "0:studio.day", "-", "0:studio.night", "0:-" }) && bob.Writes.Single() == "1:studio.night",
        "network traffic contains only changed IDs and clear markers");
    var hostPets = new[] { (21u, "cat", "cat"), (22u, "dog", "dog") };
    var guestPets = new[] { (22u, "", " dog "), (21u, "", "cat") };
    uint hostPet = Sync.MatchPet(hostPets, "cat");
    uint guestPet = Sync.MatchPet(guestPets, "dog");
    Require(hostPet == 21 && guestPet == 22, "guest identifies the replicated nameplate without host fields");
    Require(Sync.MatchPet(new[] { (21u, "cat", ""), (22u, "", "cat") }, "cat") == 0 &&
        Sync.MatchPet(new[] { (21u, "", "") }, "") == 0, "no guessing on duplicate or empty names");
    aliceChoice.Pet = "studio.day";
    bobChoice.Pet = "studio.night";
    bobChoice.DefaultPet = "studio.night";
    bobChoice.PetOverrides[1] = "local.guest";
    aFiles.Add("studio.night");
    aliceChoice.DefaultPet = "studio.day";
    a.Tick(alice, aliceChoice, aFiles.Contains, 5.5, hostPet);
    b.Tick(bob, bobChoice, bFiles.Contains, 5.5, Sync.MatchPet(new[] { (22u, "", "") }, "dog"));
    a.Tick(alice, aliceChoice, aFiles.Contains, 5.5, hostPet);
    Require(a.PetModel(null, 22, aliceChoice, aFiles.Contains) == "studio.day", "guest nameplate pending");
    b.Tick(bob, bobChoice, bFiles.Contains, 6, guestPet);
    a.Tick(alice, aliceChoice, aFiles.Contains, 6, hostPet);
    Require(a.PetModel(null, 22, aliceChoice, aFiles.Contains) == "studio.night" &&
        b.PetRoute(null, 22) == "local-id" && a.PetRoute(null, 22) == "peer-id",
        "guest pet changes on both clients after late nameplate replication");
    aFiles.Remove("studio.night");
    string PetSeen(int? slot, uint id) => b.PetModel(slot, id, bobChoice, bFiles.Contains);
    Require(alice.Pets[1] == "21:studio.day" && alice.Pets[2] == "22:studio.night", "pet ID and model only");
    Require(PetSeen(null, 21) == "local.guest" && PetSeen(null, 22) == "studio.night", "each pet has a distinct owner");
    Require(a.PetModel(0, 22, aliceChoice, aFiles.Contains) == "studio.day", "direct authority beats inferred ownership");
    bFiles.Add("studio.day");
    Require(PetSeen(null, 21) == "studio.day" && PetSeen(0, 0) == "studio.day", "exact pet model wins");
    bFiles.Remove("studio.day");
    bobChoice.PetOverrides[1] = "absent.pet";
    Require(PetSeen(null, 21) == "studio.night", "missing override uses pet default");
    bobChoice.PetOverrides[1] = "";
    Require(PetSeen(null, 21) == "", "explicit stock pet");
    bobChoice.PetOverrides[1] = "local.guest";
    alice.Values[3] = "2:-";
    alice.Pets[3] = "21:local.guest";
    b.Tick(bob, bobChoice, bFiles.Contains, 7, 22);
    Require(PetSeen(null, 21) == "studio.night" && PetSeen(0, 21) == "local.guest", "ambiguous network ID");
    alice.Values.Remove(3);
    alice.Pets[1] = "21:../bad";
    b.Tick(bob, bobChoice, bFiles.Contains, 8, 22);
    Require(PetSeen(null, 21) == "studio.night" && b.PetId(1) == "", "malformed pet data rejected");
    aliceChoice.Share = false;
    a.Tick(alice, aliceChoice, aFiles.Contains, 9, 21);
    b.Tick(bob, bobChoice, bFiles.Contains, 9, 22);
    Require(alice.Pets[1] == "-" && b.PetId(1) == "" && PetSeen(null, 21) == "studio.night", "pet sharing off");
    aliceChoice.Share = true;
    aliceChoice.Pet = "";
    a.Tick(alice, aliceChoice, aFiles.Contains, 10, 21);
    b.Tick(bob, bobChoice, bFiles.Contains, 10, 22);
    Require(PetSeen(null, 21) == "", "owner chose original");
    alice.Values.Remove(1);
    b.Tick(bob, bobChoice, bFiles.Contains, 11, 22);
    Require(PetSeen(null, 21) == "studio.night", "departed pet owner removed");
    bobChoice.DefaultPet = "";
    Require(PetSeen(null, 21) == "", "unknown pet without default");
    File.WriteAllText(settings, "{\"Mine\":\"foo/bar\"}");
    Reject(() => Selections.Load(settings), "invalid model ID in preferences");
    Require(File.ReadAllText(settings).Contains("foo/bar"), "invalid settings preserved");

    if (args.Length > 1) throw new ArgumentException("Pass one VRM file");
    TestFixture(VrmFixture.Create());
    var spring = new SpringSegment(1, 2, -1, .02f, 1, .5f, Vector3.Zero, Array.Empty<int>());
    var tip = Vector3.UnitY;
    Vector3 Step(SpringSegment segment, Vector3 prev, params SpringObstacle[] hits) =>
        SpringSolver.Step(segment, Vector3.Zero, tip, 1, prev, tip, 1f / 60, 1f / 60, 1, hits);
    Require(Step(spring, tip) == tip, "resting spring is stable");
    Require(Step(spring, tip - Vector3.UnitX).X > 0, "spring inertia");
    Require(Step(spring with { Drag = 1 }, tip - Vector3.UnitX) == tip, "full drag stops inertia");
    Require(Step(spring with { Gravity = Vector3.UnitX }, tip).X > 0, "world gravity");
    var contact = tip + Vector3.UnitX * .05f;
    var sphere = new SpringObstacle(contact, contact, .1f);
    var capsule = new SpringObstacle(contact - Vector3.UnitZ, contact + Vector3.UnitZ, .1f);
    foreach (var hit in new[] { sphere, capsule })
    {
        var pushed = Step(spring with { Colliders = new[] { 0 } }, tip, hit);
        Require(pushed.X < -.06f && MathF.Abs(pushed.Length() - 1) < 1e-5f, "spring contact and length");
    }
    foreach (string path in args)
    {
        using var input = File.OpenRead(path);
        var model = VrmFile.Read(input);
        Require(model.Groups.Length > 0 && model.Info.Triangles > 0, "external model geometry");
        var shapes = model.Groups.SelectMany(g => g.Shapes).ToArray();
        Console.WriteLine("Nonzero face shapes: " + string.Join(", ", shapes
            .Where(s => s.Positions.Any(v => v != 0)).Select(s => s.Key).Distinct()));
        Require(model.Groups.All(g => g.Shapes.All(s => s.Positions.Length == g.Vertices.Length &&
            (s.Normals == null || s.Normals.Length == g.Vertices.Length))), "external expression lengths");
        Require(model.Groups.Any(g => g.Bones.Length > 0 && g.Weights.Length > 0), "external model skin");
        Require(VrmFile.ReadDetails(input).Id == model.Info.Id, "external model identity");
        var world = new Matrix4x4[model.Nodes.Length];
        var positions = new Dictionary<BoneSlot, Vector3>();
        for (int i = 0; i < model.Nodes.Length; i++)
        {
            var node = model.Nodes[i];
            var p = node.Pose;
            world[i] = Matrix4x4.CreateScale(p[7], p[8], p[9]) *
                Matrix4x4.CreateFromQuaternion(new Quaternion(p[3], p[4], p[5], p[6])) *
                Matrix4x4.CreateTranslation(p[0], p[1], p[2]);
            if (node.Parent >= 0) world[i] *= world[node.Parent];
            if (node.BoneSlot != BoneSlot.None) positions.Add(node.BoneSlot, world[i].Translation);
        }
        var shoulders = (positions[BoneSlot.LeftArm] + positions[BoneSlot.RightArm]) * .5f;
        float torso = Vector3.Distance(shoulders, positions[BoneSlot.Hips]);
        float heldScale = CreaturePose.HeldScale(.105f, .102f, .088f, torso);
        Require(Math.Abs(heldScale * torso - .295f) < .0001f, "VRM held torso matches source");
        Console.WriteLine($"First-person torso {heldScale * torso:F3} m, scale vs previous cap {heldScale * positions[BoneSlot.Head].Y / (.42f * .85f):F2}x");
        foreach (var (upper, joint, end) in new[]
        {
            (BoneSlot.LeftArm, BoneSlot.LeftForeArm, BoneSlot.LeftHand),
            (BoneSlot.RightArm, BoneSlot.RightForeArm, BoneSlot.RightHand),
            (BoneSlot.LeftUpLeg, BoneSlot.LeftLeg, BoneSlot.LeftFoot),
            (BoneSlot.RightUpLeg, BoneSlot.RightLeg, BoneSlot.RightFoot)
        })
        {
            float upperLength = Vector3.Distance(positions[upper], positions[joint]);
            float lowerLength = Vector3.Distance(positions[joint], positions[end]);
            foreach (var goal in new[] { Vector3.Zero, new Vector3(.15f, -.28f, .09f), Vector3.UnitZ * 2 })
            {
                var solved = CreaturePose.Solve(goal, Vector3.UnitZ, Vector3.UnitX, upperLength, lowerLength);
                Require(Math.Abs(solved.Joint.Length() - upperLength) < .0001f &&
                    Math.Abs(Vector3.Distance(solved.Joint, solved.End) - lowerLength) < .0001f,
                    "retargeting preserves VRM segment lengths " + upper);
            }
        }
        if (model.Springs is { } rig)
        {
            var obstacles = rig.Colliders.Select(c => new SpringObstacle(
                Vector3.Transform(c.Offset, world[c.Node]), Vector3.Transform(c.Tail, world[c.Node]), c.Radius)).ToArray();
            int simulated = 0;
            foreach (var segment in rig.Segments)
            {
                var origin = world[segment.Head].Translation;
                var current = world[segment.Tail].Translation;
                var previous = current;
                float span = Vector3.Distance(origin, current);
                if (span < .00001f) continue;
                var axis = (current - origin) / span;
                for (int frame = 0; frame < 240; frame++)
                {
                    var head = origin + Vector3.UnitX * (.05f * MathF.Sin(frame * .1f));
                    var next = SpringSolver.Step(segment, head, axis, span, previous, current, 1f / 60, 1f / 60, 1, obstacles);
                    if (!(MathF.Abs(Vector3.Distance(head, next) - span) < .0001f))
                        throw new Exception("Unstable external spring");
                    previous = current;
                    current = next;
                }
                simulated++;
            }
            Console.WriteLine($"SpringBone: {rig.Chains} chains, {simulated}/{rig.Segments.Length} segments x 240 frames, {obstacles.Length} colliders");
        }
        foreach (bool isLeft in new[] { true, false })
        {
            var pose = new HandPose(positions, isLeft);
            Require(pose.Fingers.All(f => MathF.Abs(f.Axis.Length() - 1) < .001f && f.Closed > f.Relaxed),
                "valid procedural bend axes and angles");
            Console.WriteLine($"Left={isLeft} joints={pose.Fingers.Count} forward={pose.Forward} palm={pose.Palm}");
        }
        Console.WriteLine($"{Path.GetFileName(path)} · {model.Info.Name} · {model.Groups.Length} meshes · "
            + $"{model.Groups.Sum(g => g.Vertices.Length / 3)} vertices · {model.Info.Triangles} triangles · "
            + $"{model.Info.Draws} draws · {model.Maps.Length} textures · {model.Info.Id}");
    }

    void TestFixture(byte[] bytes)
    {
        var model = VrmFile.Read(new MemoryStream(bytes));
        var bareId = "vrm." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
        Require(model.Info.Id == bareId && model.Groups.Length > 0 && model.Info.Triangles > 0, "bare model");
        Require(model.Groups.Any(g => g.Bones.Length > 0 && g.Weights.Length > 0), "skinned model");
        string folder = ModInfo.ModelDirectory(directory);
        Require(folder == Path.Combine(directory, "ShiftAtMidnight-VRMAvatarMod", "Models"), "game-root model location");
        Require(Catalog.Scan(folder).Models.Count == 0 && Directory.Exists(folder), "create empty model directory on first scan");
        string file = Path.Combine(folder, "item.vrm");
        File.WriteAllBytes(file, bytes);
        Require(Catalog.Scan(folder).Find(bareId)?.Info.Name == model.Info.Name, "identity independent of filename");
        string metadata = Path.Combine(folder, "avatar.json");
        File.WriteAllText(metadata, """{"id":"studio.test","model":"item.vrm"}""");
        var entry = Catalog.Scan(folder).Find("studio.test");
        Require(entry?.Load().Info.Id == "studio.test", "explicit package ID");
        File.WriteAllText(metadata, """{"id":"studio.updated"}""");
        Reject(() => entry.Load(), "different ID after scan");
        Require(Catalog.Scan(folder).Find("studio.updated") != null, "single model in folder");
        File.WriteAllText(metadata, """{"id":"studio.test","model":"../item.vrm"}""");
        Require(Catalog.Scan(folder).Issues.Count == 1, "no cross-directory model reference");
        File.WriteAllText(metadata, """{"id":"studio.test"}""");
        File.WriteAllBytes(Path.Combine(directory, "bad.vrm"), new byte[32]);
        var scan = Catalog.Scan(directory);
        Require(scan.Has(modelId) && scan.Issues.Count == 1, "bad file isolation");
        string duplicate = Path.Combine(directory, "duplicate");
        Directory.CreateDirectory(duplicate);
        File.Copy(file, Path.Combine(duplicate, "copy.vrm"));
        File.Copy(metadata, Path.Combine(duplicate, "avatar.json"));
        scan = Catalog.Scan(directory);
        Require(!scan.Has(modelId) && scan.Conflicts.Contains(modelId), "duplicate ID not selected");
        foreach (int end in new[] { 0, 19, 31, 45, bytes.Length / 2, bytes.Length - 1 })
            Reject(() => VrmFile.Read(new MemoryStream(bytes, 0, end)), "truncated GLB");
        var bad = (byte[])bytes.Clone();
        bad[0] = 0;
        Reject(() => VrmFile.Read(new MemoryStream(bad)), "magic");
        Reject(() => VrmFile.Read(new MemoryStream(bytes), "file/path"), "manifest ID");
        CheckGlb(bytes);
        var group = model.Groups.Single();
        Require(model.Info is { Triangles: 1, Draws: 1, Portrait.Width: 1 }, "embedded metadata");
        Require(model.Maps.Single() is { Width: 1, Height: 1 }, "embedded texture");
        Require(model.Materials.Single() is { Mode: SurfaceMode.Cutout, DoubleSided: true, Texture: 0 }, "material");
        Require(group.Vertices[3] == -1 && group.UV[1] == 1 && group.UV[5] == 0, "mirror X and flip UV");
        Require(group.Sections.Single().Triangles.SequenceEqual(new[] { 0, 2, 1 }), "triangle winding");
        Require(group.InverseBind[28] == .25f && group.InverseBind[29] == -1, "bind transform");
        Require(group.Counts.All(c => c == 2) && group.Weights[0].Index == 1 &&
            Math.Abs(group.Weights[0].Weight - .8f) < .0001f, "sorted normalized skin weights");
        Require(model.Nodes[group.Bones[1]].Pose[0] == -.25f, "scene transform");
        Require(model.Nodes.Where(n => n.BoneSlot >= BoneSlot.LeftHandThumb1).Select(n => n.BoneSlot)
            .SequenceEqual(new[] { BoneSlot.LeftHandPinky1, BoneSlot.RightHandThumb1,
                BoneSlot.RightHandThumb2, BoneSlot.RightHandThumb3 }), "optional little finger and VRM 1.0 thumb chain");
    }

    void CheckGlb(byte[] bytes)
    {
        int length = BitConverter.ToInt32(bytes, 12);
        Model Changed(Action<System.Text.Json.Nodes.JsonNode> change)
        {
            var json = System.Text.Json.Nodes.JsonNode.Parse(bytes.AsSpan(20, length));
            change(json);
            var replacement = System.Text.Encoding.UTF8.GetBytes(json.ToJsonString());
            using var output = new MemoryStream();
            output.Write(bytes, 0, 12);
            int len = (replacement.Length + 3) & ~3;
            output.Write(BitConverter.GetBytes(len));
            output.Write(bytes, 16, 4);
            output.Write(replacement);
            while (output.Position % 4 != 0) output.WriteByte(32);
            output.Write(bytes, 20 + length, bytes.Length - 20 - length);
            output.Position = 8;
            output.Write(BitConverter.GetBytes(checked((int)output.Length)));
            return VrmFile.Read(output, "studio.test");
        }
        void Bad(Action<System.Text.Json.Nodes.JsonNode> change, string name) => Reject(() => Changed(change), name);
        void AddFace(System.Text.Json.Nodes.JsonNode j)
        {
            j["extensions"]["VRMC_vrm"]["expressions"] = System.Text.Json.Nodes.JsonNode.Parse("""
                {"preset":{"blink":{"isBinary":true,"morphTargetBinds":[{"node":15,"index":0,"weight":0.75}]},
                           "aa":{"morphTargetBinds":[{"node":15,"index":1,"weight":1}]}}}
                """);
            j["meshes"][0]["primitives"][0]["targets"] = System.Text.Json.Nodes.JsonNode.Parse(
                """[{"POSITION":7},{"POSITION":0,"NORMAL":1}]""");
            j["accessors"].AsArray().Add(System.Text.Json.Nodes.JsonNode.Parse("""
                {"componentType":5126,"type":"VEC3","count":3,"sparse":{"count":1,
                  "indices":{"bufferView":1,"byteOffset":1,"componentType":5121},"values":{"bufferView":2}}}
                """));
        }
        var expressions = Changed(AddFace).Groups[0].Shapes;
        Require(expressions.Length == 2 && expressions[0].Key == Preset.Blink && expressions[0].Binary &&
            expressions[0].Weight == .75f && expressions[0].Positions[3] == -1, "sparse mirrored blink");
        Require(expressions[1].Key == Preset.Aa && expressions[1].Normals.Length == 9, "dense mouth normals");
        Bad(j => { AddFace(j); j["accessors"][7]["sparse"]["indices"]["byteOffset"] = 3; }, "bad sparse index range");
        void NamedFace(System.Text.Json.Nodes.JsonNode j)
        {
            AddFace(j);
            j["meshes"][0]["extras"] = System.Text.Json.Nodes.JsonNode.Parse("""
                {"targetNames":["まばたき","vrc.Blink","vrc.v_aa","vrc.v_ih","vrc.v_ou","vrc.v_e","vrc.v_oh"]}
                """);
            var targets = j["meshes"][0]["primitives"][0]["targets"].AsArray();
            for (int i = 0; i < 5; i++) targets.Add(System.Text.Json.Nodes.JsonNode.Parse("""{"POSITION":7}"""));
        }
        var partial = Changed(NamedFace).Groups[0].Shapes;
        Require(partial.Length == 6 && partial.Single(s => s.Key == Preset.Blink).Binary &&
            partial.Single(s => s.Key == Preset.Aa).Normals != null, "explicit VRM bindings win per preset");
        var named = Changed(j =>
        {
            NamedFace(j);
            j["extensions"]["VRMC_vrm"].AsObject().Remove("expressions");
        }).Groups[0].Shapes;
        Require(named.Single(s => s.Key == Preset.Blink).Normals != null &&
            named.Select(s => s.Key).SequenceEqual(new[] { Preset.Blink, Preset.Aa, Preset.Ih, Preset.Ou, Preset.Ee, Preset.Oh }),
            "VRChat blink beats earlier MMD name and all five vowels resolve without expressions");
        var mmd = Changed(j =>
        {
            NamedFace(j);
            j["extensions"]["VRMC_vrm"]["expressions"]["preset"].AsObject().Clear();
            j["meshes"][0]["extras"]["targetNames"][1] = "vrc.blinkLeft";
            j["meshes"][0]["extras"]["targetNames"][2] = "あ";
        }).Groups[0].Shapes;
        Require(mmd.Single(s => s.Key == Preset.Blink).Normals == null && !mmd.Any(s => s.Key == Preset.Aa),
            "MMD blink only, no partial names or MMD vowels");
        Finish Material(string mode, string toon = null) => Changed(j =>
        {
            var m = j["materials"][0];
            m["alphaMode"] = mode;
            if (toon != null)
                m["extensions"] = new System.Text.Json.Nodes.JsonObject
                {
                    ["VRMC_materials_mtoon"] = System.Text.Json.Nodes.JsonNode.Parse(toon)
                };
        }).Materials.Single();
        const string depth = """{"specVersion":"1.0","transparentWithZWrite":true,"renderQueueOffsetNumber":1}""";
        Require(Material("BLEND", depth) is { TransparentWithZWrite: true, RenderQueueOffset: 1,
            Mode: SurfaceMode.Transparent, DoubleSided: true, Texture: 0 }, "MToon depth-writing blend");
        Require(Material("BLEND", """{"transparentWithZWrite":true}""") is
            { TransparentWithZWrite: true, RenderQueueOffset: 0 }, "MToon default depth queue");
        Require(Material("BLEND", """{"renderQueueOffsetNumber":-4}""") is
            { TransparentWithZWrite: false, RenderQueueOffset: -4 }, "MToon regular blend");
        Require(Material("BLEND") is { TransparentWithZWrite: false, RenderQueueOffset: 0 }, "glTF blend defaults");
        Require(Material("BLEND", """{"transparentWithZWrite":true,"renderQueueOffsetNumber":10}""").RenderQueueOffset == 9
            && Material("BLEND", """{"renderQueueOffsetNumber":-10}""").RenderQueueOffset == -9, "MToon queue limits");
        foreach (var mode in new[] { "MASK", "OPAQUE" })
            Require(Material(mode, depth) is { TransparentWithZWrite: false, RenderQueueOffset: 0 }, "ignore blend settings on " + mode);
        Reject(() => Material("BLEND", """{"transparentWithZWrite":"true"}"""), "invalid MToon depth flag");
        void AddSpring(System.Text.Json.Nodes.JsonNode j)
        {
            j["extensions"]["VRMC_springBone"] = System.Text.Json.Nodes.JsonNode.Parse("""
                {"specVersion":"1.0",
                 "colliders":[{"node":0,"shape":{"capsule":{"offset":[1,0,0],"tail":[2,0,0],"radius":0.2}}}],
                 "colliderGroups":[{"colliders":[0]}],
                 "springs":[{"center":0,"joints":[{"node":16},{"node":18}],"colliderGroups":[0]}]}
                """);
        }
        Require(Changed(_ => { }).Springs == null, "no springs without extension");
        var rig = Changed(AddSpring).Springs;
        var segment = rig.Segments.Single();
        Require(segment.Center == 1 && segment.Drag == .5f && segment.Stiffness == 1 &&
            segment.Colliders.Single() == 0 && segment.Head < segment.Tail, "center, defaults and indirect ancestry");
        Require(rig.Colliders[0].Offset.X == -1 && rig.Colliders[0].Tail.X == -2, "spring coordinates mirror X");
        Bad(j => { AddSpring(j); j["extensions"]["VRMC_springBone"]["colliderGroups"][0]["colliders"][0] = 3; }, "invalid collider");
        Bad(j => { AddSpring(j); j["extensions"]["VRMC_springBone"]["springs"][0]["joints"][1]["node"] = 19; }, "unrelated spring bones");
        Bad(j => { AddSpring(j); j["extensions"]["VRMC_springBone"]["springs"][0]["joints"][0]["dragForce"] = 2; }, "invalid drag");
        Bad(j => j["extensions"]["VRMC_vrm"]["specVersion"] = "0.0", "non-1.0");
        Bad(j => j["buffers"][0]["uri"] = "external.bin", "external buffer");
        Bad(j => j["images"][0]["uri"] = "external.png", "external image");
        Bad(j => j["extensions"]["VRMC_vrm"]["humanoid"]["humanBones"].AsObject().Remove("hips"), "missing hips");
        Bad(j => j["scenes"][0]["nodes"].AsArray().Add(j["scenes"][0]["nodes"][0].GetValue<int>()), "duplicate root");
        Bad(j => j["skins"][0]["joints"][0] = int.MaxValue, "bad joint");
        Bad(j => j["bufferViews"][0]["byteOffset"] = int.MaxValue, "buffer overflow");
        Bad(j => j["bufferViews"][0]["byteLength"] = 1, "accessor range");
        Bad(j => j["accessors"][0]["count"] = int.MaxValue, "accessor size");
    }
    Console.WriteLine($"PASS · {count} checks");
}
finally
{
    Directory.Delete(directory, true);
}

internal sealed class FakeRoom : IRoom
{
    public ulong Lobby { get; set; } = 1;
    public ulong Self { get; init; } = 1;
    public ulong Owner { get; set; } = 1;
    public int LocalSlot => (int)Self - 1;
    public Dictionary<ulong, string> Values { get; init; } = new() { { 1, "" } };
    public readonly List<string> Writes = new();
    public IReadOnlyList<ulong> Members => Values.Keys.ToArray();
    public Dictionary<ulong, string> Pets { get; init; } = new();
    public Dictionary<ulong, string> Creatures { get; init; } = new();
    public Dictionary<ulong, string> Monsters { get; init; } = new();
    public Dictionary<ulong, string> Prints { get; init; } = new();
    public Dictionary<ulong, string> Remains { get; init; } = new();
    public string Read(ulong member, string key) => key switch
    {
        ModInfo.MonsterKey => Monsters.GetValueOrDefault(member),
        ModInfo.RoachDeathKey => Prints.GetValueOrDefault(member),
        ModInfo.RemainsKey => Remains.GetValueOrDefault(member),
        ModInfo.CreatureKey => Creatures.GetValueOrDefault(member),
        ModInfo.PetKey => Pets.GetValueOrDefault(member),
        _ => Values[member]
    };
    public void Write(string key, string value)
    {
        if (key == ModInfo.MonsterKey) Monsters[Self] = value;
        else if (key == ModInfo.RoachDeathKey) Prints[Self] = value;
        else if (key == ModInfo.RemainsKey) Remains[Self] = value;
        else if (key == ModInfo.CreatureKey) Creatures[Self] = value;
        else if (key == ModInfo.PetKey) Pets[Self] = value;
        else { Writes.Add(value); Values[Self] = value; }
    }
}

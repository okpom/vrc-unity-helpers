#if UNITY_EDITOR
// Tabako Hand Positions: editor window for Satania's Tabako System with the Nokisita hand position add-on.
//
// Needs: VRChat Avatars SDK, Modular Avatar, Satania Tabako System (already on the avatar), Nokisita Tabako add-on (in the project).
// Install: put this file in any folder named "Editor" under Assets.
// Open: Tools > Tabako Hand Positions. Select the avatar in the Hierarchy first.
//
// SETUP
//  Set up: adds the add-on (the prefab with the generic hand gestures) and fits it to the avatar, as in the add-on author's guide
//  for avatars without a prefab of their own:
//   - scales the add-on evenly, so that R_Hand0 is at the height of Satania's cigarette
//   - moves R_Hand0 onto the cigarette, and R_Hand1-6 with it
//   - makes L_Hand0-6 the mirror image of R_Hand0-6
//   - lets the cigarette follow the add-on (MA Bone Proxy). The cigarette stays where it is now for "Default".
//  Running it again replaces the add-on. Saved hand poses are kept, changed hand positions are not.
//  Mirror: copies your changed right hand positions 1-6 to the left hand.
//
// EDIT MODE
//  The buttons Default and 1-6 show the cigarette and the fingers in the Scene view as they will be in-game.
//  Cigarette: "Select cigarette", then move it with the normal Unity tools. The change stays in the scene.
//  Fingers: use the sliders, or click a joint dot in the Scene view (Shift-click for several) and drag the blue ring (bend)
//  or the green ring (spread, base joints only). Ctrl+Z and Ctrl+Y work as usual.
//  Save writes the finger pose to copies in Assets/Tabako_addon_custom_poses/<avatar name>/. The original files never change.
//  Reset, closing the window or Play mode puts everything back. The preview is never saved into the scene.
//
// PLAY MODE (with Gesture Manager)
//  "Select cigarette" makes a handle for the active hand position. Move it, then Save. The change is applied when Play mode ends.
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

public class TabakoHandPositions : EditorWindow
{
    const string Title = "Tabako Hand Positions";
    const string AddonPrefabGuid = "c2a6adfaa3171b34f984d543f67a30ca"; // Nokisita/Tabako_add-on/Prefab/Lasyusha/Lasyusha_Tabako_add-on.prefab
    const string HoldClipGuid = "c23f62eb0aa6d2043b827514e1e08429"; // Tabako System/Resource/Animator/Gesture/hands_tabacco.anim
    const string AddonName = "Tabako_add-on (Nokisita)";
    const string HoldOverrideName = "Satania Custom Hold Pose",
        HoldMotionName = "Gesture_Tabacco"; // IOverrideHandGesture: "Cigarette"
    const string PoseParameter = "Nokisita_Tabako";
    const string PoseRoot = "Assets/Tabako_addon_custom_poses";
    const int NoBone = 55,
        KeepWorldPose = 2,
        GestureLayer = 3; // values of MA Bone Proxy and MA Merge Animator

    // Everything that exists for both hands is an array: 0 = right, 1 = left.
    static readonly string[] SideName =  { "Right hand", "Left hand" },
        Letter =  { "R", "L" },
        Kanji =  { "右手", "左手" },
        Muscle =  { "RightHand.", "LeftHand." };
    static readonly string[] Fingers =  { "Thumb", "Index", "Middle", "Ring", "Little" },
        Parts =  { "Spread", "1 Stretched", "2 Stretched", "3 Stretched" };
    static readonly Color BendColor = new Color(0.35f, 0.6f, 1f),
        SpreadColor = new Color(0.35f, 0.9f, 0.45f);

    static string PositionName(int k) => k == 0 ? "Default" : "position " + k;

    [MenuItem("Tools/Tabako Hand Positions")]
    static void Open()
    {
        GetWindow<TabakoHandPositions>(Title);
    }

    string status = "";
    Vector2 scroll;

    // =================================================================
    // Window
    // =================================================================
    void OnEnable()
    {
        saveChangesMessage = "The hand pose has unsaved changes. Save them before closing?";
        SceneView.duringSceneGui += OnSceneGUI;
        Undo.undoRedoPerformed += OnUndoRedo;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        EditorSceneManager.sceneSaving += OnSceneSaving;
        EditorSceneManager.sceneSaved += OnSceneSaved;
        AssemblyReloadEvents.beforeAssemblyReload += RestorePreview;
    }

    void OnDisable()
    {
        RestorePreview();
        StopEditing(true);
        SceneView.duringSceneGui -= OnSceneGUI;
        Undo.undoRedoPerformed -= OnUndoRedo;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        EditorSceneManager.sceneSaving -= OnSceneSaving;
        EditorSceneManager.sceneSaved -= OnSceneSaved;
        AssemblyReloadEvents.beforeAssemblyReload -= RestorePreview;
    }

    // Unity calls this when the window is closed with unsaved changes and the user chooses to save.
    public override void SaveChanges()
    {
        if (SaveFingers())
            base.SaveChanges();
    }

    // Play mode shows live values, so refresh it regularly. Edit mode redraws on input.
    void OnInspectorUpdate()
    {
        if (EditorApplication.isPlaying)
            Repaint();
    }

    void OnPlayModeChanged(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.ExitingEditMode)
        {
            if (FingersDirty)
                Debug.LogWarning(
                    "["
                        + Title
                        + "] Unsaved hand pose changes were discarded when entering Play mode."
                );
            RestorePreview();
        }
        if (change == PlayModeStateChange.ExitingPlayMode)
        {
            StopEditing(false);
            ClearPlay();
        }
        status = "";
    }

    void OnGUI()
    {
        if (EditorApplication.isPlaying)
            DrawPlayMode();
        else if (EditorApplication.isPlayingOrWillChangePlaymode)
            EditorGUILayout.HelpBox("Changing Play mode...", MessageType.Info);
        else
            DrawEditMode();
        EditorGUILayout.LabelField(status, EditorStyles.wordWrappedMiniLabel);
    }

    void DrawEditMode()
    {
        GUILayout.Label("Setup", EditorStyles.boldLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            // Dialogs end the current GUI pass, therefore ExitGUI after every button that can show one.
            if (GUILayout.Button("Set up add-on"))
            {
                SetUp();
                GUIUtility.ExitGUI();
            }
            if (GUILayout.Button("Mirror right positions to left"))
            {
                MirrorRightToLeft();
                GUIUtility.ExitGUI();
            }
        }

        GUILayout.Space(6);
        for (int side = 0; side < 2; side++)
        {
            GUILayout.Label(SideName[side], EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
                for (int k = 0; k < 7; k++)
                {
                    bool on = previewing && previewSide == side && previewIndex == k;
                    if (
                        GUILayout.Toggle(on, k == 0 ? "Default" : k.ToString(), GUI.skin.button)
                        && !on
                    )
                    {
                        StartPreview(side, k);
                        GUIUtility.ExitGUI();
                    }
                }
        }

        GUILayout.Space(6);
        using (new EditorGUI.DisabledScope(!previewing))
        using (new EditorGUILayout.HorizontalScope())
        {
            if (
                GUILayout.Button(
                    previewing
                        ? "Select cigarette (" + PreviewHand.name + ")"
                        : "Select cigarette (pick a position first)"
                )
            )
            {
                Selection.activeTransform = PreviewHand;
                Tools.current = Tool.Move;
                EditorGUIUtility.PingObject(PreviewHand);
            }
            if (GUILayout.Button("Reset (put everything back)"))
            {
                if (
                    !FingersDirty
                    || EditorUtility.DisplayDialog(
                        Title,
                        "The hand pose has unsaved changes. Discard them and reset?",
                        "Discard and reset",
                        "Cancel"
                    )
                )
                    RestorePreview();
                GUIUtility.ExitGUI();
            }
        }
        if (previewing)
            DrawFingers();
    }

    // =================================================================
    // Finding things. Component types are looked up by name, so this file needs no references to the SDK or Modular Avatar.
    // =================================================================
    class Rig
    {
        public Transform avatar,
            satania,
            addon;
        public readonly Transform[] cigarette = new Transform[2]; // Satania's タバコ_右手 / タバコ_左手
        public readonly Transform[] follow = new Transform[2]; // the add-on's 右手_ / 左手_, which follow the active hand position
        public readonly Transform[][] hands = new Transform[2][]; // the add-on's R_Hand0-6 / L_Hand0-6

        // False if something is missing.
        public bool ReadAddon(Transform root)
        {
            addon = root;
            for (int side = 0; side < 2; side++)
            {
                hands[side] = Enumerable
                    .Range(0, 7)
                    .Select(k =>
                        root.Find("追従先/" + Letter[side] + "/" + Letter[side] + "_Hand" + k)
                    )
                    .ToArray();
                follow[side] = root.Cast<Transform>()
                    .FirstOrDefault(t => t.name.StartsWith(Kanji[side] + "_"));
                if (follow[side] == null || hands[side].Any(t => t == null))
                    return false;
            }
            return true;
        }

        public bool Complete =>
            avatar != null
            && satania != null
            && addon != null
            && cigarette.Concat(follow).Concat(hands[0]).Concat(hands[1]).All(t => t != null);
    }

    // Finds the selected avatar (or the only one with Satania Tabako). Shows a message and returns null if something is missing.
    static Rig FindRig(bool withAddon)
    {
        var rig = new Rig { avatar = FindAvatar() };
        if (rig.avatar == null)
            return Fail(
                "Select the avatar (the object with the VRC Avatar Descriptor) in the Hierarchy and try again."
            );
        rig.satania = FindSatania(rig.avatar);
        if (rig.satania == null)
            return Fail(
                "No Satania Tabako object was found under "
                    + rig.avatar.name
                    + ". Add it to the avatar first."
            );
        for (int side = 0; side < 2; side++)
            rig.cigarette[side] = rig.satania.Find("追従先/タバコ/タバコ_" + Kanji[side]);
        if (rig.cigarette.Any(t => t == null))
            return Fail(
                "追従先/タバコ/タバコ_右手 and タバコ_左手 were not found under "
                    + rig.satania.name
                    + "."
            );
        if (!withAddon)
            return rig;
        Transform addon = rig.avatar.Cast<Transform>().FirstOrDefault(IsAddon);
        if (addon == null)
            return Fail(
                "No hand position add-on was found on "
                    + rig.avatar.name
                    + ". Click \"Set up add-on\" first."
            );
        return rig.ReadAddon(addon)
            ? rig
            : Fail(
                "The add-on does not have the expected R_Hand0-6, L_Hand0-6, 右手_ and 左手_ objects."
            );
    }

    static Rig Fail(string message)
    {
        EditorUtility.DisplayDialog(Title, message, "OK");
        return null;
    }

    static bool IsAddon(Transform t) =>
        t.Find("追従先/R/R_Hand0") != null
        && t.Cast<Transform>().Any(c => c.name.StartsWith("右手_"));

    static Transform FindAvatar()
    {
        for (Transform t = Selection.activeTransform; t != null; t = t.parent)
            if (Find(t, "VRCAvatarDescriptor") != null)
                return t;
        var all = Avatars(false).Where(t => FindSatania(t) != null).ToList();
        return all.Count == 1 ? all[0] : null;
    }

    static IEnumerable<Transform> Avatars(bool includeInactive)
    {
        System.Type type = FindType("VRCAvatarDescriptor");
        return type == null
            ? Enumerable.Empty<Transform>()
            : Object
                .FindObjectsOfType(type, includeInactive)
                .OfType<Component>()
                .Select(c => c.transform);
    }

    static Transform FindSatania(Transform avatar) =>
        avatar
            .GetComponentsInChildren<Transform>(true)
            .FirstOrDefault(t =>
                t.Find("オブジェクト") != null
                && t.Find("コンタクト") != null
                && t.Find("追従先/タバコ/タバコ_右手") != null
            );

    static Component Find(Transform t, string type) =>
        t.GetComponents<Component>().FirstOrDefault(c => c != null && c.GetType().Name == type);

    static Component FindGestureAnimator(Transform addon) =>
        addon
            .GetComponents<Component>()
            .FirstOrDefault(c =>
                c != null
                && c.GetType().Name == "ModularAvatarMergeAnimator"
                && new SerializedObject(c).FindProperty("layerType").intValue == GestureLayer
            );

    static readonly Dictionary<string, System.Type> types = new Dictionary<string, System.Type>();

    static System.Type FindType(string name)
    {
        if (!types.TryGetValue(name, out System.Type type))
            types[name] = type = TypeCache
                .GetTypesDerivedFrom<Component>()
                .FirstOrDefault(t => t.Name == name);
        return type;
    }

    static string EnumName(SerializedProperty p) =>
        p != null && p.enumValueIndex >= 0 && p.enumValueIndex < p.enumNames.Length
            ? p.enumNames[p.enumValueIndex]
            : "";

    static Object GetReference(Component c, string property) =>
        c == null ? null : new SerializedObject(c).FindProperty(property).objectReferenceValue;

    static void SetReference(Component c, string property, Object value)
    {
        var so = new SerializedObject(c);
        so.FindProperty(property).objectReferenceValue = value;
        so.ApplyModifiedProperties(); // records Undo itself
        PrefabUtility.RecordPrefabInstancePropertyModifications(c);
    }

    static Pose World(Transform t) => new Pose(t.position, t.rotation);

    static void Move(Transform t, Vector3 position, Quaternion rotation)
    {
        Undo.RecordObject(t, "Move " + t.name);
        t.SetPositionAndRotation(position, rotation);
        PrefabUtility.RecordPrefabInstancePropertyModifications(t);
    }

    static int BeginUndo(string name)
    {
        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName(name);
        return Undo.GetCurrentGroup();
    }

    static void Finish(int undoGroup, GameObject changed, string message)
    {
        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(changed.scene);
        Debug.Log("[" + Title + "] " + message);
        EditorUtility.DisplayDialog(
            Title,
            message + "\n\nSave the scene (Ctrl+S). Undo with Ctrl+Z.",
            "OK"
        );
    }

    // =================================================================
    // Setup
    // =================================================================
    void SetUp()
    {
        RestorePreview();
        Rig rig = FindRig(false);
        if (rig == null)
            return;
        Component[] proxies = rig
            .cigarette.Select(t => Find(t, "ModularAvatarBoneProxy"))
            .ToArray();
        if (proxies.Any(p => p == null))
        {
            Fail("タバコ_右手 and タバコ_左手 need an MA Bone Proxy, but none was found.");
            return;
        }
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            AssetDatabase.GUIDToAssetPath(AddonPrefabGuid)
        );
        if (prefab == null)
        {
            Fail(
                "The prefab Lasyusha_Tabako_add-on of the Nokisita add-on was not found in the project."
            );
            return;
        }

        List<Transform> old = rig.avatar.Cast<Transform>().Where(IsAddon).ToList();
        if (
            !EditorUtility.DisplayDialog(
                Title,
                "Avatar: "
                    + rig.avatar.name
                    + "\nSatania Tabako: "
                    + rig.satania.name
                    + "\n\nThis adds the hand position add-on, fits it to your current cigarette positions and makes the cigarette follow it."
                    + (
                        old.Count > 0
                            ? "\n\nThe avatar already has the add-on. It is deleted and set up again: your changes to its R_Hand / L_Hand positions are lost, saved hand poses are kept."
                            : ""
                    ),
                old.Count > 0 ? "Delete and redo" : "Set up",
                "Cancel"
            )
        )
            return;

        int undo = BeginUndo("Set up Tabako hand positions");
        Object poses = old.Select(t => GetReference(FindGestureAnimator(t), "animator"))
            .FirstOrDefault(c =>
                c != null && AssetDatabase.GetAssetPath(c).StartsWith(PoseRoot + "/")
            );
        foreach (Transform t in old)
            Undo.DestroyObjectImmediate(t.gameObject);

        var addon = (GameObject)PrefabUtility.InstantiatePrefab(prefab, rig.avatar);
        Undo.RegisterCreatedObjectUndo(addon, "Add Tabako add-on");
        addon.name = AddonName;
        Transform root = addon.transform;
        root.localPosition = Vector3.zero;
        root.localRotation = Quaternion.identity;
        root.localScale = Vector3.one;
        if (!rig.ReadAddon(root))
        {
            Undo.RevertAllDownToGroup(undo);
            Fail(
                "The add-on prefab does not have the expected R_Hand0-6, L_Hand0-6, 右手_ and 左手_ objects."
            );
            return;
        }

        Transform cigarette = rig.cigarette[0];
        Transform[] right = rig.hands[0];
        float scale =
            (cigarette.position.y - root.position.y) / (right[0].position.y - root.position.y);
        if (float.IsNaN(scale) || scale < 0.5f || scale > 2f)
        {
            Undo.RevertAllDownToGroup(undo);
            Fail(
                "The add-on would need the scale "
                    + scale.ToString("0.###")
                    + ", which is outside 0.5 to 2. Check that タバコ_右手 is at the avatar's right hand."
            );
            return;
        }
        Undo.RecordObject(root, "Scale add-on");
        root.localScale = Vector3.one * scale;
        PrefabUtility.RecordPrefabInstancePropertyModifications(root);

        // R_Hand0 goes onto the cigarette. R_Hand1-6 keep their place relative to it, as if they were its children.
        Vector3[] positions = right
            .Select(t => right[0].InverseTransformPoint(t.position))
            .ToArray();
        Quaternion[] rotations = right
            .Select(t => Quaternion.Inverse(right[0].rotation) * t.rotation)
            .ToArray();
        Move(right[0], cigarette.position, cigarette.rotation);
        for (int k = 1; k < right.Length; k++)
            Move(right[k], right[0].TransformPoint(positions[k]), right[0].rotation * rotations[k]);
        MirrorHands(rig, 0);

        // In-game 右手_ / 左手_ follow the active hand position. Put them at position 0 before the cigarette is attached to them.
        for (int side = 0; side < 2; side++)
        {
            Move(rig.follow[side], rig.hands[side][0].position, rig.hands[side][0].rotation);
            var so = new SerializedObject(proxies[side]);
            so.FindProperty("boneReference").intValue = NoBone;
            so.FindProperty("subPath").stringValue = AnimationUtility.CalculateTransformPath(
                rig.follow[side],
                rig.avatar
            );
            so.FindProperty("attachmentMode").intValue = KeepWorldPose;
            so.ApplyModifiedProperties();
            PrefabUtility.RecordPrefabInstancePropertyModifications(proxies[side]);
        }

        Component gesture = FindGestureAnimator(root);
        if (poses != null && gesture != null)
            SetReference(gesture, "animator", poses);
        Selection.activeGameObject = addon;
        Finish(
            undo,
            addon,
            "Hand positions set up (scale "
                + scale.ToString("0.###")
                + ")."
                + (poses != null ? " Saved hand poses were kept." : "")
        );
    }

    void MirrorRightToLeft()
    {
        RestorePreview();
        Rig rig = FindRig(true);
        if (
            rig == null
            || !EditorUtility.DisplayDialog(
                Title,
                "This copies R_Hand1-6 to L_Hand1-6, mirrored across the center of "
                    + rig.avatar.name
                    + ". Your current left positions 1-6 are replaced. Default (0) is not changed.",
                "Mirror",
                "Cancel"
            )
        )
            return;
        int undo = BeginUndo("Mirror hand positions to left");
        MirrorHands(rig, 1);
        Finish(
            undo,
            rig.addon.gameObject,
            "The left hand positions 1-6 now mirror the right ones."
        );
    }

    // Mirrors across the avatar's X = 0 plane, the same way as the R_Hand and L_Hand objects in the add-on's own prefab.
    static void MirrorHands(Rig rig, int first)
    {
        for (int k = first; k < 7; k++)
        {
            Transform from = rig.hands[0][k];
            Vector3 p = rig.avatar.InverseTransformPoint(from.position);
            Quaternion q = Quaternion.Inverse(rig.avatar.rotation) * from.rotation;
            Move(
                rig.hands[1][k],
                rig.avatar.TransformPoint(new Vector3(-p.x, p.y, p.z)),
                rig.avatar.rotation * new Quaternion(q.x, -q.y, -q.z, q.w)
            );
        }
    }

    // =================================================================
    // Edit mode: preview of the cigarette
    // =================================================================
    Rig rig;
    Transform holder; // Satania's オブジェクト/タバコ
    Transform[] followers,
        followerTargets; // the visible cigarette, and what it follows
    Pose holderHome,
        cigaretteHome; // local
    readonly Pose[] cigaretteStart = new Pose[2],
        followStart = new Pose[2]; // world, when the preview started
    bool previewing,
        suspended;
    int previewSide,
        previewIndex;

    Transform PreviewHand => rig.hands[previewSide][previewIndex];

    void StartPreview(int side, int k)
    {
        if (FingersDirty)
        {
            int choice = EditorUtility.DisplayDialogComplex(
                Title,
                "The hand pose for " + PositionName(previewIndex) + " has unsaved changes.",
                "Save",
                "Cancel",
                "Discard"
            );
            if (choice == 1 || (choice == 0 && !SaveFingers()))
                return;
        }
        if (!previewing)
        {
            Rig found = FindRig(true);
            if (found == null)
                return;
            holder = found.satania.Find("オブジェクト/タバコ");
            if (holder == null)
            {
                Fail("オブジェクト/タバコ was not found under " + found.satania.name + ".");
                return;
            }
            rig = found;
            animator = rig.avatar.GetComponent<Animator>();
            gestureAnimator = FindGestureAnimator(rig.addon);

            System.Type type = FindType("IFollowSatabakoObject");
            Component[] shown =
                type == null
                    ? new Component[0]
                    : rig
                        .avatar.GetComponentsInChildren(type, true)
                        .Where(c =>
                            EnumName(new SerializedObject(c).FindProperty("_object")) == "Tabako"
                        )
                        .ToArray();
            followers = shown.Select(c => c.transform).ToArray();
            followerTargets = shown
                .Select(c => c.GetType().GetProperty("target")?.GetValue(c) as Transform)
                .ToArray();

            holderHome = new Pose(holder.localPosition, holder.localRotation);
            cigaretteHome = new Pose(
                rig.cigarette[0].localPosition,
                rig.cigarette[0].localRotation
            );
            for (int i = 0; i < 2; i++)
            {
                cigaretteStart[i] = World(rig.cigarette[i]);
                followStart[i] = World(rig.follow[i]);
            }
            previewing = true;
            EditorApplication.update += PreviewTick;
        }
        previewSide = side;
        previewIndex = k;
        status = "Previewing: " + SideName[side].ToLowerInvariant() + ", " + PositionName(k) + ".";
        ShowCigarette();
        LoadFingers();
    }

    void PreviewTick()
    {
        if (suspended)
            return;
        if (holder != null && rig.Complete)
        {
            ShowCigarette();
            return;
        }
        RestorePreview();
        status = "Preview stopped, because the avatar, Satania Tabako or the add-on changed.";
    }

    // In-game, 右手_ / 左手_ takes the place of the active R_Hand / L_Hand, and the cigarette keeps its offset to that object.
    void ShowCigarette()
    {
        Pose start = cigaretteStart[previewSide],
            follow = followStart[previewSide];
        Quaternion turn = PreviewHand.rotation * Quaternion.Inverse(follow.rotation);
        Vector3 position = PreviewHand.position + turn * (start.position - follow.position);
        Quaternion rotation = turn * start.rotation;

        // The holder and its constraint source (タバコ_右手) both move, so it does not matter if constraints run in edit mode.
        bool moved = holder.position != position || holder.rotation != rotation;
        if (moved)
        {
            rig.cigarette[0].SetPositionAndRotation(position, rotation);
            holder.SetPositionAndRotation(position, rotation);
        }
        if (SyncFollowers() || moved)
            RefreshScene();
    }

    // Satania's follow component only updates when Unity thinks that the scene changed, so the visible cigarette is moved here too.
    bool SyncFollowers()
    {
        bool moved = false;
        for (int i = 0; i < followers.Length; i++)
        {
            Transform t = followers[i],
                target = followerTargets[i];
            if (
                t == null
                || target == null
                || (t.position == target.position && t.rotation == target.rotation)
            )
                continue;
            t.SetPositionAndRotation(target.position, target.rotation);
            moved = true;
        }
        return moved;
    }

    static void RefreshScene()
    {
        EditorApplication.QueuePlayerLoopUpdate();
        SceneView.RepaintAll();
    }

    void PutBack()
    {
        if (holder != null)
        {
            holder.localPosition = holderHome.position;
            holder.localRotation = holderHome.rotation;
        }
        Transform cigarette = rig.cigarette[0];
        if (cigarette != null)
        {
            cigarette.localPosition = cigaretteHome.position;
            cigarette.localRotation = cigaretteHome.rotation;
        }
        RestoreBones(null);
        SyncFollowers();
        RefreshScene();
    }

    void RestorePreview()
    {
        if (!previewing)
            return;
        EditorApplication.update -= PreviewTick;
        PutBack();
        previewing = suspended = false;
        rig = null;
        fingerClip = null;
        joints.Clear();
        bones.Clear();
        if (poseHandler != null)
        {
            poseHandler.Dispose();
            poseHandler = null;
        }
        Undo.ClearUndo(this);
        hasUnsavedChanges = false;
        status = "Avatar and cigarette put back.";
        Repaint();
    }

    // While Unity writes the scene file, everything is put back. The preview, with unsaved changes, returns afterwards.
    void OnSceneSaving(UnityEngine.SceneManagement.Scene scene, string path)
    {
        if (!previewing || suspended)
            return;
        PutBack();
        suspended = true;
    }

    void OnSceneSaved(UnityEngine.SceneManagement.Scene scene)
    {
        if (!suspended)
            return;
        suspended = false;
        if (holder == null || !rig.Complete)
        {
            RestorePreview();
            return;
        }
        ShowCigarette();
        ApplyFingers();
    }

    // =================================================================
    // Edit mode: finger pose. One value for each finger and part: index = finger * 4 + part (0 spread, 1-3 bend).
    // =================================================================
    [SerializeField]
    float[] fingers = new float[20]; // serialized, so that Unity's own Undo and Redo work on it
    readonly float[] savedFingers = new float[20];
    bool bothHands,
        editJoints = true;
    AnimationClip fingerClip;
    Component gestureAnimator;
    Animator animator;
    HumanPoseHandler poseHandler;
    readonly List<(
        Transform t,
        Vector3 position,
        Quaternion rotation,
        Vector3 scale,
        int hand
    )> bones = new List<(Transform, Vector3, Quaternion, Vector3, int)>(); // hand: 0 right fingers, 1 left fingers, -1 other

    bool FingersDirty =>
        previewing
        && fingerClip != null
        && Enumerable
            .Range(0, fingers.Length)
            .Any(i => !Mathf.Approximately(fingers[i], savedFingers[i]));

    static string FingerKey(int side, int i) => Muscle[side] + Fingers[i / 4] + "." + Parts[i % 4];

    void DrawFingers()
    {
        GUILayout.Space(8);
        GUILayout.Label(
            "Hand pose: "
                + SideName[previewSide].ToLowerInvariant()
                + ", "
                + PositionName(previewIndex)
                + (FingersDirty ? "  (unsaved changes)" : ""),
            EditorStyles.boldLabel
        );
        if (fingerClip == null)
        {
            EditorGUILayout.HelpBox(
                "No hand pose animation was found for this position.",
                MessageType.Warning
            );
            return;
        }
        EditorGUILayout.LabelField(
            "Animation: " + AssetDatabase.GetAssetPath(fingerClip),
            EditorStyles.miniLabel
        );

        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUI.BeginChangeCheck();
            editJoints = GUILayout.Toggle(
                editJoints,
                "Edit joints in Scene view",
                GUILayout.ExpandWidth(false)
            );
            GUILayout.Space(12);
            bothHands = GUILayout.Toggle(
                bothHands,
                "Apply to both hands",
                GUILayout.ExpandWidth(false)
            );
            if (EditorGUI.EndChangeCheck())
                ApplyFingers();
        }
        if (editJoints)
            EditorGUILayout.LabelField(
                joints.Count == 0
                    ? "Click a dot on a finger joint in the Scene view to select it. Shift-click to select several."
                    : "Selected: "
                        + string.Join(", ", joints.Select(JointLabel))
                        + ". Drag the blue ring to bend"
                        + (Active.y == 0 ? ", the green ring to spread." : ".")
                        + (
                            joints.Count > 1
                                ? " All selected joints turn together."
                                : " Shift-click to select more joints."
                        ),
                EditorStyles.wordWrappedMiniLabel
            );

        scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.MinHeight(200));
        for (int i = 0; i < fingers.Length; i++)
        {
            if (i % 4 == 0)
                GUILayout.Label(Fingers[i / 4], EditorStyles.miniBoldLabel);
            bool spread = i % 4 == 0;
            Color old = GUI.color;
            if (joints.Any(j => j.x == i / 4 && (spread ? j.y == 0 : j.y == i % 4 - 1)))
                GUI.color = spread ? SpreadColor : BendColor;
            EditorGUI.BeginChangeCheck();
            float value = EditorGUILayout.Slider(Parts[i % 4], fingers[i], -5f, 5f);
            if (EditorGUI.EndChangeCheck())
                ChangeFingers(() => fingers[i] = value);
            GUI.color = old;
        }
        EditorGUILayout.EndScrollView();

        using (new EditorGUI.DisabledScope(!FingersDirty))
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Revert"))
            {
                StopTyping();
                ChangeFingers(() => savedFingers.CopyTo(fingers, 0));
            }
            if (GUILayout.Button(bothHands ? "Save (both hands)" : "Save"))
            {
                SaveFingers();
                GUIUtility.ExitGUI();
            }
        }
    }

    // Unity puts everything that happens in one mouse drag into one Undo step.
    void ChangeFingers(System.Action change)
    {
        Undo.RecordObject(this, "Change hand pose");
        change();
        FingersChanged();
    }

    void OnUndoRedo()
    {
        if (!previewing || suspended || fingerClip == null)
            return;
        StopTyping();
        FingersChanged();
    }

    // A number field that is being typed in would keep showing its old value.
    static void StopTyping()
    {
        GUIUtility.keyboardControl = 0;
        EditorGUIUtility.editingTextField = false;
    }

    void FingersChanged()
    {
        ApplyFingers();
        measured = false;
        hasUnsavedChanges = FingersDirty;
        Repaint();
    }

    void LoadFingers()
    {
        joints.Clear();
        Undo.ClearUndo(this); // old steps belong to another hand pose
        hasUnsavedChanges = false;
        fingerClip = FindPoseClip(previewSide, previewIndex);
        if (fingerClip == null)
        {
            RestoreBones(null);
            return;
        }
        for (int i = 0; i < fingers.Length; i++)
        {
            AnimationCurve curve = AnimationUtility.GetEditorCurve(
                fingerClip,
                Binding(FingerKey(previewSide, i))
            );
            fingers[i] = savedFingers[i] =
                curve != null && curve.length > 0 ? curve.keys[curve.length - 1].value : 0f;
        }
        ApplyFingers();
    }

    // Pose only the fingers. Every other bone goes back to its pose in the editor.
    void ApplyFingers()
    {
        if (fingerClip == null || !PreparePose())
            return;
        RestoreBones(null);
        var pose = new HumanPose();
        poseHandler.GetHumanPose(ref pose);
        for (int side = 0; side < 2; side++)
        {
            if (side != previewSide && !bothHands)
                continue;
            for (int i = 0; i < fingers.Length; i++)
                if (Muscles.TryGetValue(PlainName(FingerKey(side, i)), out int muscle))
                    pose.muscles[muscle] = fingers[i];
        }
        poseHandler.SetHumanPose(ref pose);
        RestoreBones(hand => hand >= 0 && (bothHands || hand == previewSide));
        SceneView.RepaintAll();
    }

    void RestoreBones(System.Func<int, bool> except)
    {
        foreach (var b in bones)
        {
            if (b.t == null || (except != null && except(b.hand)))
                continue;
            b.t.localPosition = b.position;
            b.t.localRotation = b.rotation;
            b.t.localScale = b.scale;
        }
    }

    bool PreparePose()
    {
        if (poseHandler != null)
            return true;
        if (animator == null || animator.avatar == null || !animator.avatar.isHuman)
        {
            status = "The avatar has no humanoid Animator, so hand poses cannot be shown.";
            return false;
        }
        poseHandler = new HumanPoseHandler(animator.avatar, animator.transform);
        bones.Clear();
        void Add(Transform t, int hand)
        {
            if (t != null)
                bones.Add((t, t.localPosition, t.localRotation, t.localScale, hand));
        }
        Add(animator.transform, -1);
        for (var b = HumanBodyBones.Hips; b < HumanBodyBones.LastBone; b++)
            Add(
                animator.GetBoneTransform(b),
                b >= HumanBodyBones.RightThumbProximal && b <= HumanBodyBones.RightLittleDistal ? 0
                    : b >= HumanBodyBones.LeftThumbProximal && b <= HumanBodyBones.LeftLittleDistal
                        ? 1
                    : -1
            );
        return true;
    }

    // Animations call a muscle "LeftHand.Index.1 Stretched", Unity's list calls it "Left Index 1 Stretched".
    static string PlainName(string s) =>
        s.Replace("Hand.", "").Replace(".", "").Replace(" ", "").ToLowerInvariant();

    static Dictionary<string, int> muscles;
    static Dictionary<string, int> Muscles =>
        muscles
        ?? (
            muscles = Enumerable
                .Range(0, HumanTrait.MuscleCount)
                .ToDictionary(i => PlainName(HumanTrait.MuscleName[i]))
        );

    static EditorCurveBinding Binding(string muscle) =>
        EditorCurveBinding.FloatCurve("", typeof(Animator), muscle);

    // =================================================================
    // Edit mode: finger joints in the Scene view
    // =================================================================
    class Axis
    {
        public Vector3 local;
        public float degrees;
    } // axis in the space of the parent bone, degrees for a change of 1

    // x: finger, y: joint from base (0) to tip (2). The last one is the active joint: it carries the rings.
    readonly List<Vector2Int> joints = new List<Vector2Int>();
    readonly Dictionary<Vector2Int, Axis> bendAxes = new Dictionary<Vector2Int, Axis>(),
        spreadAxes = new Dictionary<Vector2Int, Axis>();
    bool measured;
    Quaternion bendRing = Quaternion.identity,
        spreadRing = Quaternion.identity;

    Vector2Int Active => joints[joints.Count - 1];

    string JointLabel(Vector2Int j) => Fingers[j.x] + " " + (j.y + 1);

    Transform JointBone(Vector2Int j) =>
        animator.GetBoneTransform(
            (
                previewSide == 0
                    ? HumanBodyBones.RightThumbProximal
                    : HumanBodyBones.LeftThumbProximal
            )
                + j.x * 3
                + j.y
        );

    void OnSceneGUI(SceneView view)
    {
        if (!editJoints || !previewing || suspended || fingerClip == null || poseHandler == null)
            return;
        Event e = Event.current;
        if (e.type == EventType.MouseMove)
            view.Repaint(); // highlight under the mouse

        for (int i = 0; i < Fingers.Length * 3; i++)
        {
            var j = new Vector2Int(i / 3, i % 3);
            Transform bone = JointBone(j);
            if (bone == null)
                continue;
            bool selected = joints.Contains(j),
                active = selected && Active == j;
            float size = HandleUtility.GetHandleSize(bone.position) * (selected ? 0.035f : 0.025f);
            Handles.color =
                active ? Color.yellow
                : selected ? new Color(1f, 0.65f, 0.1f)
                : Color.white;
            if (
                !Handles.Button(
                    bone.position,
                    Quaternion.identity,
                    size,
                    size * 1.5f,
                    Handles.DotHandleCap
                )
            )
                continue;
            // Shift-click adds a joint, makes a selected joint the active one, or removes the active one.
            if (e.shift)
                joints.Remove(j);
            else
                joints.Clear();
            if (!e.shift || !active)
                joints.Add(j);
            measured = false;
            Repaint();
        }
        if (joints.Count == 0)
            return;

        if (!measured && GUIUtility.hotControl == 0)
            MeasureAxes();
        Transform bone0 = JointBone(Active);
        if (bone0 == null || bone0.parent == null)
            return;
        float ring = HandleUtility.GetHandleSize(bone0.position) * 0.22f;
        Handles.color = Color.yellow;
        Handles.Label(
            bone0.position + view.camera.transform.up * ring * 1.3f,
            JointLabel(Active) + (joints.Count > 1 ? "  (+" + (joints.Count - 1) + ")" : ""),
            EditorStyles.whiteBoldLabel
        );
        DrawRing(bone0, bendAxes, ring, BendColor, ref bendRing, false);
        DrawRing(bone0, spreadAxes, ring * 0.8f, SpreadColor, ref spreadRing, true);
    }

    // Turning the ring by some degrees turns every selected joint by the same degrees, each around its own axis.
    void DrawRing(
        Transform bone,
        Dictionary<Vector2Int, Axis> axes,
        float radius,
        Color color,
        ref Quaternion ring,
        bool spread
    )
    {
        if (!axes.TryGetValue(Active, out Axis own))
            return;
        Vector3 axis = (bone.parent.rotation * own.local).normalized;
        Handles.color = color;
        EditorGUI.BeginChangeCheck();
        Quaternion now = Handles.Disc(ring, bone.position, axis, radius, false, 0f);
        if (!EditorGUI.EndChangeCheck())
            return;
        (now * Quaternion.Inverse(ring)).ToAngleAxis(out float angle, out Vector3 turned);
        ring = now;
        if (float.IsNaN(angle) || turned == Vector3.zero)
            return;
        if (angle > 180f)
            angle -= 360f;
        if (Vector3.Dot(turned, axis) < 0f)
            angle = -angle;
        ChangeFingers(() =>
        {
            foreach (Vector2Int j in joints)
                if (axes.TryGetValue(j, out Axis a))
                    fingers[FingerIndex(j, spread)] += angle / a.degrees;
        });
    }

    static int FingerIndex(Vector2Int joint, bool spread) =>
        joint.x * 4 + (spread ? 0 : joint.y + 1);

    // Finds how each selected bone turns: change its value a little and compare the rotation.
    void MeasureAxes()
    {
        measured = true;
        bendAxes.Clear();
        spreadAxes.Clear();
        bendRing = spreadRing = Quaternion.identity;
        foreach (Vector2Int j in joints)
        {
            Transform bone = JointBone(j);
            if (bone == null || bone.parent == null)
                continue;
            Measure(bone, FingerIndex(j, false), bendAxes, j);
            if (j.y == 0)
                Measure(bone, FingerIndex(j, true), spreadAxes, j);
        }
        ApplyFingers();
    }

    void Measure(Transform bone, int index, Dictionary<Vector2Int, Axis> axes, Vector2Int joint)
    {
        const float step = 0.05f;
        float value = fingers[index];
        ApplyFingers();
        Quaternion before = bone.rotation;
        fingers[index] = value + step;
        ApplyFingers();
        (bone.rotation * Quaternion.Inverse(before)).ToAngleAxis(out float angle, out Vector3 axis);
        fingers[index] = value;
        if (angle > 180f)
        {
            angle = 360f - angle;
            axis = -axis;
        }
        if (angle < 0.01f || axis == Vector3.zero)
            return;
        axes[joint] = new Axis
        {
            local = Quaternion.Inverse(bone.parent.rotation) * axis.normalized,
            degrees = angle / step,
        };
    }

    // =================================================================
    // Hand pose files
    // =================================================================

    // Default: Satania's holding pose. 1-6: the animation that the add-on's Gesture controller plays for that position.
    AnimationClip FindPoseClip(int side, int k)
    {
        if (k == 0)
        {
            var custom = GetReference(FindHoldOverride(), "customMotion") as AnimationClip;
            return custom != null
                ? custom
                : AssetDatabase.LoadAssetAtPath<AnimationClip>(
                    AssetDatabase.GUIDToAssetPath(HoldClipGuid)
                );
        }
        var controller = GetReference(gestureAnimator, "animator") as AnimatorController;
        return controller == null
            ? null
            : controller
                .layers.Where(l => l.name.EndsWith("_" + Letter[side]))
                .SelectMany(l => Transitions(l.stateMachine))
                .Where(t =>
                    t.destinationState != null
                    && t.conditions.Any(c =>
                        c.parameter == PoseParameter
                        && c.mode == AnimatorConditionMode.Equals
                        && Mathf.RoundToInt(c.threshold) == k
                    )
                )
                .Select(t => t.destinationState.motion as AnimationClip)
                .FirstOrDefault();
    }

    static IEnumerable<AnimatorStateTransition> Transitions(AnimatorStateMachine m) =>
        m
            .anyStateTransitions.Concat(m.states.SelectMany(s => s.state.transitions))
            .Concat(m.stateMachines.SelectMany(s => Transitions(s.stateMachine)));

    // Satania's own way to give an avatar another holding pose: an IOverrideHandGesture component set to "Cigarette".
    Component FindHoldOverride()
    {
        System.Type type = FindType("IOverrideHandGesture");
        return type == null
            ? null
            : rig
                .avatar.GetComponentsInChildren(type, true)
                .FirstOrDefault(c =>
                    EnumName(new SerializedObject(c).FindProperty("overrideMotion"))
                    == HoldMotionName
                );
    }

    // False if nothing was saved.
    bool SaveFingers()
    {
        if (!MakeCopies())
            return false;
        for (int side = 0; side < 2; side++)
        {
            if (side != previewSide && !bothHands)
                continue;
            AnimationClip clip = FindPoseClip(side, previewIndex);
            if (clip == null)
                clip = FindPoseClip(previewSide, previewIndex); // no file of its own for the other hand
            if (clip == null)
            {
                status = "No hand pose animation was found to save to.";
                return false;
            }
            if (side == previewSide)
                fingerClip = clip;
            for (int i = 0; i < fingers.Length; i++)
            {
                EditorCurveBinding binding = Binding(FingerKey(side, i));
                AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, binding);
                float value = fingers[i];
                Keyframe[] keys =
                    curve != null && curve.length > 0
                        ? curve.keys
                        : new[]
                        {
                            new Keyframe(0f, 0f),
                            new Keyframe(clip.length > 0f ? clip.length : 1f / 60f, 0f),
                        };
                for (int k = 0; k < keys.Length; k++)
                    keys[k].value = value;
                AnimationUtility.SetEditorCurve(clip, binding, new AnimationCurve(keys));
            }
            EditorUtility.SetDirty(clip);
        }
        AssetDatabase.SaveAssets();
        fingers.CopyTo(savedFingers, 0);
        hasUnsavedChanges = false;
        status =
            "Saved "
            + PositionName(previewIndex)
            + (bothHands ? " for both hands" : "")
            + " in "
            + AssetDatabase.GetAssetPath(fingerClip)
            + ".";
        return true;
    }

    // Before the first save: copies the original files to a folder for this avatar and makes the avatar use the copies.
    bool MakeCopies()
    {
        bool hold = previewIndex == 0;
        Object current = hold
            ? FindPoseClip(previewSide, 0)
            : GetReference(gestureAnimator, "animator");
        System.Type overrideType = FindType("IOverrideHandGesture");
        if (current == null || (hold && overrideType == null))
        {
            status = hold
                ? "Satania's holding pose or its IOverrideHandGesture component was not found."
                : "The add-on's Gesture controller was not found.";
            return false;
        }

        string name = new string(
                rig.avatar.name.Select(c =>
                        char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_'
                    )
                    .ToArray()
            ),
            folder = PoseRoot + "/" + name;
        if (AssetDatabase.GetAssetPath(current).StartsWith(folder + "/"))
            return true;
        if (
            !EditorUtility.DisplayDialog(
                Title,
                "Save copies of the "
                    + (hold ? "holding pose" : "add-on's hand poses")
                    + " for "
                    + rig.avatar.name
                    + "?\n\nFolder: "
                    + folder
                    + "\nThe original files are not changed.",
                "Copy and save",
                "Cancel"
            )
        )
            return false;
        if (!AssetDatabase.IsValidFolder(PoseRoot))
            AssetDatabase.CreateFolder("Assets", PoseRoot.Substring("Assets/".Length));
        if (!AssetDatabase.IsValidFolder(folder))
            AssetDatabase.CreateFolder(PoseRoot, name);

        Object copy = Copy(current, folder);
        if (copy == null)
        {
            status = "Could not copy " + current.name + ".";
            return false;
        }
        if (hold)
        {
            Component component = FindHoldOverride();
            if (component == null)
            {
                var go = new GameObject(HoldOverrideName);
                go.transform.SetParent(rig.satania, false);
                component = go.AddComponent(overrideType);
                Undo.RegisterCreatedObjectUndo(go, "Add custom hold pose");
                var so = new SerializedObject(component);
                SerializedProperty motion = so.FindProperty("overrideMotion");
                motion.enumValueIndex = System.Array.IndexOf(motion.enumNames, HoldMotionName);
                so.ApplyModifiedProperties();
            }
            SetReference(component, "customMotion", copy);
        }
        else
        {
            var controller = (AnimatorController)copy;
            var copies = new Dictionary<Motion, Motion>();
            foreach (AnimationClip clip in controller.animationClips.Distinct())
                if (
                    AssetDatabase.GetAssetPath(clip).EndsWith(".anim")
                    && Copy(clip, folder) is AnimationClip c
                )
                    copies[clip] = c;
            foreach (AnimatorControllerLayer layer in controller.layers)
                Replace(layer.stateMachine, copies);
            EditorUtility.SetDirty(controller);
            SetReference(gestureAnimator, "animator", controller);
        }
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(rig.avatar.gameObject.scene);
        return true;
    }

    static Object Copy(Object asset, string folder)
    {
        string from = AssetDatabase.GetAssetPath(asset),
            to = AssetDatabase.GenerateUniqueAssetPath(
                folder + "/" + System.IO.Path.GetFileName(from)
            );
        return AssetDatabase.CopyAsset(from, to) ? AssetDatabase.LoadMainAssetAtPath(to) : null;
    }

    static void Replace(AnimatorStateMachine machine, Dictionary<Motion, Motion> copies)
    {
        foreach (ChildAnimatorState s in machine.states)
        {
            s.state.motion = Replace(s.state.motion, copies);
            EditorUtility.SetDirty(s.state);
        }
        foreach (ChildAnimatorStateMachine m in machine.stateMachines)
            Replace(m.stateMachine, copies);
    }

    static Motion Replace(Motion motion, Dictionary<Motion, Motion> copies)
    {
        if (motion == null)
            return null;
        if (copies.TryGetValue(motion, out Motion copy))
            return copy;
        if (motion is BlendTree tree)
        {
            ChildMotion[] children = tree.children;
            for (int i = 0; i < children.Length; i++)
                children[i].motion = Replace(children[i].motion, copies);
            tree.children = children;
            EditorUtility.SetDirty(tree);
        }
        return motion;
    }

    // =================================================================
    // Play mode: move the cigarette for the active hand position
    // =================================================================
    readonly SerializedObject[] constraints = new SerializedObject[2]; // VRC Parent Constraints on the add-on's 右手_ / 左手_
    readonly Transform[] playCigarettes = new Transform[2];
    double nextSearch;
    int editSide;
    Transform editHand; // not null while editing
    GameObject handle;
    Pose handHome,
        offset; // hand: local. offset: the cigarette relative to the hand

    void DrawPlayMode()
    {
        EditorGUILayout.HelpBox(
            "1. In Gesture Manager, put the cigarette in a hand and pick a hand position.\n"
                + "2. Click Select cigarette for that hand and move the handle with the normal Unity tools.\n"
                + "3. Save, or Reset. If you switch the hand position without saving, the change is undone.\n"
                + "Saved changes are applied when you exit Play mode. Left and right are not mirrored.",
            MessageType.Info
        );

        FindConstraints();
        for (int side = 0; side < 2; side++)
        {
            Transform active = ActiveHand(side);
            GUILayout.Label(SideName[side], EditorStyles.boldLabel);
            EditorGUILayout.LabelField(
                "Active hand position: " + (active != null ? active.name : "not found")
            );
            using (new EditorGUI.DisabledScope(active == null))
                if (GUILayout.Button("Select cigarette"))
                    StartEditing(side, active);
        }

        if (editHand != null && handle != null)
        {
            GUILayout.Space(6);
            EditorGUILayout.LabelField("Editing: " + editHand.name, EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Save"))
                    SaveEdit();
                if (GUILayout.Button("Reset"))
                    ResetEdit();
                if (GUILayout.Button("Select handle"))
                    Selection.activeGameObject = handle;
                if (GUILayout.Button("Stop editing"))
                {
                    StopEditing(true);
                    status = "Stopped editing. Unsaved changes were reset.";
                }
            }
        }

        GUILayout.Space(6);
        List<SavedHand> saved = LoadSaved().hands;
        EditorGUILayout.LabelField(
            "Saved: "
                + (
                    saved.Count == 0
                        ? "none"
                        : string.Join(", ", saved.Select(h => h.name).OrderBy(n => n))
                ),
            EditorStyles.wordWrappedLabel
        );
        if (saved.Count > 0 && GUILayout.Button("Discard saved changes"))
        {
            SessionState.EraseString(SavedKey);
            status = "Saved changes discarded.";
        }
    }

    void FindConstraints()
    {
        if (
            constraints.All(c => c != null && c.targetObject != null)
            || EditorApplication.timeSinceStartup < nextSearch
        )
            return;
        nextSearch = EditorApplication.timeSinceStartup + 1.0; // searching is slow
        System.Type type = FindType("VRCParentConstraint");
        if (type == null)
            return;
        foreach (Transform avatar in Avatars(false))
        {
            Component[] all = avatar.GetComponentsInChildren(type, true);
            Component[] found = Kanji
                .Select(k => all.FirstOrDefault(c => c.name.StartsWith(k + "_")))
                .ToArray();
            if (found.Any(c => c == null))
                continue;
            Transform[] objects = avatar.GetComponentsInChildren<Transform>(true);
            for (int side = 0; side < 2; side++)
            {
                constraints[side] = new SerializedObject(found[side]);
                playCigarettes[side] = objects.FirstOrDefault(t =>
                    t.name == "タバコ_" + Kanji[side]
                );
            }
            return;
        }
    }

    void ClearPlay()
    {
        constraints[0] = constraints[1] = null;
        playCigarettes[0] = playCigarettes[1] = null;
        nextSearch = 0;
    }

    // The constraint source with the highest weight is the active R_Hand / L_Hand.
    Transform ActiveHand(int side)
    {
        SerializedObject constraint = constraints[side];
        if (constraint == null || constraint.targetObject == null)
            return null;
        constraint.Update();
        Transform best = null;
        float bestWeight = 0.001f;
        for (int i = 0; i < 16; i++)
        {
            SerializedProperty source = constraint.FindProperty("Sources.source" + i);
            if (source == null)
                break;
            var t =
                source.FindPropertyRelative("SourceTransform").objectReferenceValue as Transform;
            float weight = source.FindPropertyRelative("Weight").floatValue;
            if (t != null && weight > bestWeight)
            {
                bestWeight = weight;
                best = t;
            }
        }
        return best;
    }

    void StartEditing(int side, Transform hand)
    {
        StopEditing(true);
        Transform cigarette = playCigarettes[side] != null ? playCigarettes[side] : hand;
        editSide = side;
        editHand = hand;
        handHome = new Pose(hand.localPosition, hand.localRotation);
        Quaternion back = Quaternion.Inverse(hand.rotation);
        offset = new Pose(back * (cigarette.position - hand.position), back * cigarette.rotation);

        handle = new GameObject("Cigarette Edit Handle (" + hand.name + ")")
        {
            hideFlags = HideFlags.DontSave,
        };
        handle.transform.SetParent(hand.parent, false); // next to the hand object, so it moves with the avatar
        handle.transform.SetPositionAndRotation(cigarette.position, cigarette.rotation);
        EditorApplication.update += EditTick;
        Selection.activeGameObject = handle;
        Tools.current = Tool.Move;
        if (SceneView.lastActiveSceneView != null)
            SceneView.lastActiveSceneView.FrameSelected();
        status = "Editing " + hand.name + ". Move or rotate the handle.";
    }

    void EditTick()
    {
        if (!EditorApplication.isPlaying || handle == null || editHand == null)
        {
            StopEditing(false);
            return;
        }
        if (ActiveHand(editSide) != editHand)
        {
            status =
                "The hand position changed before saving, so the change to "
                + editHand.name
                + " was reset.";
            StopEditing(true);
            return;
        }
        // Move the hand object, so that the cigarette ends up at the handle.
        Quaternion rotation = handle.transform.rotation * Quaternion.Inverse(offset.rotation);
        Vector3 position = handle.transform.position - rotation * offset.position;
        if (editHand.position != position || editHand.rotation != rotation)
            editHand.SetPositionAndRotation(position, rotation);
    }

    void SaveEdit()
    {
        handHome = new Pose(editHand.localPosition, editHand.localRotation);
        Saved saved = LoadSaved();
        saved.hands.RemoveAll(h => h.name == editHand.name);
        saved.hands.Add(
            new SavedHand
            {
                name = editHand.name,
                position = handHome.position,
                rotation = handHome.rotation,
            }
        );
        SessionState.SetString(SavedKey, JsonUtility.ToJson(saved));
        status = "Saved " + editHand.name + ". It will be applied when you exit Play mode.";
    }

    void ResetEdit()
    {
        editHand.localPosition = handHome.position;
        editHand.localRotation = handHome.rotation;
        handle.transform.SetPositionAndRotation(
            editHand.position + editHand.rotation * offset.position,
            editHand.rotation * offset.rotation
        );
        status = "Reset " + editHand.name + ".";
    }

    void StopEditing(bool reset)
    {
        EditorApplication.update -= EditTick;
        if (reset && editHand != null)
        {
            editHand.localPosition = handHome.position;
            editHand.localRotation = handHome.rotation;
        }
        if (handle != null)
            DestroyImmediate(handle);
        handle = null;
        editHand = null;
    }

    // =================================================================
    // Changes saved in Play mode. They are kept for this editor session and applied to the scene when Play mode ends.
    // =================================================================
    const string SavedKey = "TabakoHandPositions.Saved";

    [System.Serializable]
    class SavedHand
    {
        public string name;
        public Vector3 position;
        public Quaternion rotation;
    }

    [System.Serializable]
    class Saved
    {
        public List<SavedHand> hands = new List<SavedHand>();
    }

    static Saved LoadSaved()
    {
        string text = SessionState.GetString(SavedKey, "");
        return text == "" ? new Saved() : JsonUtility.FromJson<Saved>(text);
    }

    // Works even when the window is closed.
    [InitializeOnLoadMethod]
    static void WaitForPlayMode()
    {
        EditorApplication.playModeStateChanged += change =>
        {
            if (change == PlayModeStateChange.EnteredEditMode)
                ApplySaved();
        };
    }

    static void ApplySaved()
    {
        List<SavedHand> saved = LoadSaved().hands;
        if (saved.Count == 0)
            return;
        // The selected avatar first, then all others.
        Transform addon = new[] { FindAvatar() }
            .Concat(Avatars(true))
            .Where(a => a != null)
            .SelectMany(a => a.Cast<Transform>())
            .FirstOrDefault(IsAddon);
        if (addon == null)
        {
            Fail(
                "Saved hand positions could not be applied, because the add-on was not found in the open scene.\n"
                    + "They are kept until you close Unity. Open the scene, then enter and exit Play mode to try again."
            );
            return;
        }
        int undo = BeginUndo("Apply hand positions from Play mode");
        var missing = new List<string>();
        foreach (SavedHand h in saved)
        {
            Transform t = addon.Find("追従先/" + h.name.Substring(0, 1) + "/" + h.name);
            if (t == null)
            {
                missing.Add(h.name);
                continue;
            }
            Undo.RecordObject(t, "Apply " + h.name);
            t.localPosition = h.position;
            t.localRotation = h.rotation;
            PrefabUtility.RecordPrefabInstancePropertyModifications(t);
        }
        SessionState.EraseString(SavedKey);
        Finish(
            undo,
            addon.gameObject,
            "Applied the hand positions from Play mode: "
                + string.Join(", ", saved.Select(h => h.name).Except(missing))
                + (missing.Count > 0 ? "\nNot found: " + string.Join(", ", missing) : "")
        );
    }
}
#endif

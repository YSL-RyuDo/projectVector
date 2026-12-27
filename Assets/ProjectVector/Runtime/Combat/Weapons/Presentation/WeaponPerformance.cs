using UnityEngine;

// The camera rig and the replicated weapon use one timeline. No ammo or hit state lives here.
[DefaultExecutionOrder(1600)]
[RequireComponent(typeof(WeaponPoseReset))]
public sealed class WeaponPerformance : MonoBehaviour
{
    [SerializeField] Transform viewLeft, viewRight, worldLeft, worldRight;
    [SerializeField] WeaponHolderModel mirror;
    [SerializeField] bool sentinel;
    PlayerItem inventory;
    Weapon current;
    float started, shot = -100f;
    bool reloading, empty, reverse;
    int rounds;
    readonly WeaponHandling.Playback handling = new();
    readonly ArmPose view = new(), world = new();

    void Awake()
    {
        inventory = GetComponent<PlayerItem>();
        var arms = GetComponent<PlayerMovement>()?.FirstPersonOutfitRoot;
        if (arms)
            view.rifle = arms.GetComponentInChildren<RifleHandRig>(true);
        var model = transform.Find("Model");
        if (model)
            world.rifle = model.GetComponentInChildren<RifleHandRig>(true);
        if (view.rifle)
            view.rifle.Initialize();
        if (world.rifle)
            world.rifle.Initialize();
        view.Bind(viewLeft, viewRight, transform);
        world.Bind(worldLeft, worldRight, transform);
    }

    public void Fired(Weapon weapon)
    {
        if (!weapon || !weapon.Data || weapon != inventory.GetCurrentWeapon())
            return;
        if (current != weapon)
            reloading = false;
        if (weapon.Data.weaponType == WeaponData.WeaponType.Knife)
        {
            if (current == weapon && Time.time - shot < .07f) return;
            reverse = Time.time - shot < .85f && current == weapon && !reverse;
            handling.Begin(13, 0, false, reverse);
        }
        current = weapon;
        shot = Time.time;
    }

    internal void Restore()
    {
        view.Restore();
        world.Restore();
    }

    public bool TryGetBladeGrip(Transform blade, out Vector3 center)
    {
        center = default;
        if (!view.rifle || !view.Holding(blade)) return false;
        center = view.rifle.GripCenter;
        return true;
    }

    public bool SentinelRig => sentinel;
    public bool UsesRifleHands(Weapon weapon) => view.rifle && weapon && weapon.Data && weapon.Data.weaponId is >= 0 and <= 12;

    void ReleaseRifle()
    {
        view.ReleaseRifle();
        world.ReleaseRifle();
    }

    void OnDisable()
    {
        Restore();
        ReleaseRifle();
        current = null;
        shot = -100f;
        reloading = false;
    }

    void LateUpdate()
    {
        var weapon = inventory.GetCurrentWeapon();
        if (!weapon || !weapon.Data || !inventory.IsHeldWeaponVisible)
        {
            ReleaseRifle();
            current = null;
            reloading = false;
            return;
        }
        if (current != weapon)
        {
            current = weapon;
            shot = -100f;
            reloading = false;
        }
        var data = weapon.Data;
        if (data.weaponId is < 0 or > 13) ReleaseRifle();
        bool reload = inventory.IsReloading || inventory.RemoteReloadFor(data.weaponId);
        if (reload && !reloading)
        {
            started = Time.time;
            empty = weapon.CurrentAmmo == 0;
            rounds = Mathf.Clamp(data.magSize - weapon.CurrentAmmo, 1, 6);
            handling.Begin(data.weaponId, rounds, empty, false);
        }
        reloading = reload;
        float duration = Mathf.Max(.01f, data.reloadTime);
        float phase = inventory.IsReloading ? Mathf.Clamp01(1 - inventory.ReloadRemaining / duration)
            : reload ? Mathf.Clamp01((Time.time - started) / duration) : -1;
        float elapsed = Time.time - shot;
        if (reload || data.weaponId == 13 && elapsed < .3f)
            handling.Advance(reload ? WeaponHandling.Get(data.weaponId).Phase(phase) : elapsed / .3f,
                transform.position + Vector3.up * 1.25f);
        float ads = weapon.IsAiming && !reload ? 1f : 0f;
        view.aim = data.weaponId == 13 || view.LastGun != weapon.transform ? 0 : Mathf.Lerp(view.aim,ads,1-Mathf.Exp(-18*Time.deltaTime));
        if (weapon.gameObject.activeInHierarchy && viewRight && viewRight.gameObject.activeInHierarchy)
            view.Sample(weapon.transform, data.weaponId, phase, empty, rounds, elapsed, reverse, true, sentinel);
        var clone = mirror ? mirror.VisibleWeapon(inventory.CurrentIndex) : null;
        if (clone && worldRight && worldRight.gameObject.activeInHierarchy)
            world.Sample(clone, data.weaponId, phase, empty, rounds, elapsed, reverse, false, sentinel);
    }

    // Smooth contact, hold, release. Normalized time keeps camera and observers in sync.
    static float Ease(float a, float b, float t) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));
    static float Pulse(float t, float a, float b, float c, float d) => Ease(a, b, t) * (1 - Ease(c, d, t));

    // Coordinates are metres from the lens, independent of the viewmodel's import scale.
    // World presentation uses the shoulder midpoint instead of the camera.
    static Vector3 Hip(int id) => id switch
    {
        <= 2 => new(.15f,-.162f,.33f),
        3 => new(.17f,-.15f,.333f),
        4 => new(.166f,-.178f,.245f),
        5 => new(.182f,-.151f,.25f),
        6 => new(.164f,-.182f,.25f),
        7 => new(.161f,-.148f,.235f),
        8 => new(.162f,-.179f,.28f),
        9 => new(.163f,-.171f,.235f),
        10 => new(.162f,-.226f,.25f),
        11 => new(.157f,-.13f,.275f),
        _ => new(.16f,-.168f,.255f)
    };

    // One swing clock drives the blade, body turn, supporting arm and existing sound cues.
    static void Cut(float t, bool reverse, bool fp, out Vector3 point, out Quaternion turn, out float twist)
    {
        float wind = Ease(0,.22f,t);
        float strike = Ease(.22f,.52f,t);
        float follow = Ease(.48f,.68f,t);
        float recover = Ease(.66f,1,t);
        float side = reverse ? -1 : 1;
        var idle = fp ? new Vector3(.188f,-.124f,.425f) : new Vector3(.17f,-.105f,.29f);
        var start = new Vector3(side*(reverse ? .11f : .23f),fp ? -.068f : .055f,fp ? .39f : .25f);
        var end = new Vector3(-side*(reverse ? .23f : .119f),fp ? -.097f : -.098f,fp ? .44f : .29f);
        var arc = Vector3.Lerp(start,end,strike);
        arc.z += (fp ? .095f : .10f)*Mathf.Sin(Mathf.PI*strike);
        arc += new Vector3(-side*.038f,-.051f,-.064f)*follow;
        point = Vector3.Lerp(Vector3.Lerp(idle,arc,wind),idle,recover);
        float edge = Ease(.19f,.50f,t);
        float roll = side*(-24*wind + 94*edge + 13*follow);
        turn = Quaternion.Slerp(Quaternion.Euler(17,-9,12),
            Quaternion.Euler(11+26*Mathf.Sin(Mathf.PI*strike),-side*15,roll),wind*(1-recover));
        turn *= Quaternion.AngleAxis(-side*43*Ease(.18f,.45f,t)*(1-recover),Vector3.up);
        twist = side*(18*wind-46*strike-6*follow)*(1-recover);
    }

    public static float BladeStroke(float s) =>
        Pulse(s,.21f,.55f,.61f,1) - .28f * Pulse(s,0,.165f,.21f,.39f);

    // The return cut starts across the body. Roll the blade into the arc before the arm follows.
    public static void Slash(Transform shoulder, Transform wrist, Transform frame, float phase, bool reverse, bool fp, bool compact = false)
    {
        float stroke = BladeStroke(phase);
        float across = reverse ? Pulse(phase,0,.21f,.25f,.6f) - .24f * Pulse(phase,.34f,.58f,.63f,1) : stroke;
        if (fp) across *= compact ? .62f : .81f;
        else if (reverse) across *= .68f;
        float fall = Pulse(phase,.26f,.59f,.64f,1) - .84f * Pulse(phase,0,.2f,.23f,.46f);
        float snap = Pulse(phase,.18f,.42f,.55f,.91f);
        shoulder.rotation = Quaternion.AngleAxis((fp ? -49 : -53)*across,frame.up)
            * Quaternion.AngleAxis((fp ? 6 : reverse && fall < 0 ? 6 : 19)*fall - (fp ? 11*snap : 0),frame.right)*shoulder.rotation;
        var elbow = wrist.parent;
        elbow.rotation = Quaternion.AngleAxis(-9*across,frame.up)*elbow.rotation;
        wrist.rotation = Quaternion.AngleAxis((reverse ? -54 : 60)*snap,frame.forward)
            * Quaternion.AngleAxis((fp ? 5 : 14)*fall,frame.right)*wrist.rotation;
    }

    sealed class ArmPose
    {
        Transform hand, fore, upper, right, gun, actor, swordArm;
        public RifleHandRig rifle;
        bool rifleActive;
        public Transform LastGun => gun;
        public bool Holding(Transform blade) => posed && gun == blade && boundId == 13;
        GameObject looseRound;
        int roundType = -1;
        void PresentRound(Transform root, int id, Vector3 position, Quaternion rotation)
        {
            if (!looseRound || roundType != id)
            {
                if (looseRound) Object.Destroy(looseRound);
                string key = id == 2 ? "Loader" : id == 5 ? "Shell" : "Round";
                var asset = Resources.Load<GameObject>("Handling/" + key);
                if (!asset) return;
                looseRound = Object.Instantiate(asset, (rifle ? rifle.transform : actor), false);
                roundType = id;
                foreach (var node in looseRound.GetComponentsInChildren<Transform>(true))
                    node.gameObject.layer = root.gameObject.layer;
            }
            looseRound.transform.SetPositionAndRotation(root.TransformPoint(position),root.rotation*rotation);
            float scale = Mathf.Abs(root.lossyScale.x / looseRound.transform.parent.lossyScale.x);
            looseRound.transform.localScale = Vector3.one * scale;
            looseRound.SetActive(true);
        }
        Vector3 savedGunPosition;
        Quaternion savedGunRotation, rightForeBase;
        public void ReleaseRifle()
        {
            if (rifle)
                rifle.Release();
        }
        Quaternion swordBase;
        bool twisted;
        Transform chest, viewFrame, pitchFrame;
        Quaternion chestBase;
        Vector3 sleeveBase;
        bool shifted;
        Quaternion h, f, u, r;
        bool posed;
        readonly Part feed = new(), action = new(), belt = new();
        int boundId = -1;
        public void Bind(Transform left, Transform grip, Transform owner)
        {
            actor = owner;
            pitchFrame = owner.GetComponentInChildren<FPSCameraLook>(true)?.transform;
            viewFrame = owner.GetComponent<PlayerCameraController>()?.PlayerCamera?.transform;
            if (!viewFrame) viewFrame = owner.GetComponentInChildren<Camera>(true)?.transform;
            if (grip && grip.parent)
                swordArm = grip.parent.parent;
            hand = left;
            right = grip;
            if (!hand)
                return;
            fore = hand.parent;
            upper = fore.parent;
            for (var bone = swordArm ? swordArm.parent : null; bone && bone != actor; bone = bone.parent)
                if (upper.IsChildOf(bone) && bone.name.ToLowerInvariant().Contains("spine"))
                {
                    chest = bone;
                    break;
                }
        }
        public void Restore()
        {
            if (!posed)
                return;
            posed = false;
            if (rifleActive)
            {
                if (gun)
                {
                    gun.SetLocalPositionAndRotation(savedGunPosition, savedGunRotation);
                    gun.localScale = savedScale;
                }
                if (swordArm)
                    swordArm.localRotation = swordBase;
                if (right && right.parent)
                    right.parent.localRotation = rightForeBase;
                if (rifle)
                    rifle.ResetDigits();
                rifleActive = false;
            }
            if (looseRound) looseRound.SetActive(false);
            if (twisted && chest) chest.localRotation = chestBase;
            twisted = false;
            if (upper)
                upper.localRotation = u;
            if (shifted && swordArm)
                swordArm.localPosition = sleeveBase;
            shifted = false;
            if (fore)
                fore.localRotation = f;
            if (hand)
                hand.localRotation = h;
            if (right)
                right.localRotation = r;
            feed.Restore();
            action.Restore();
            belt.Restore();
        }

        // WeaponData IDs 0–2 pistols, 3–4 SMGs, 5–6 shotguns, 7 Dragunov,
        // 8 M416, 9 AK47, 10 M249, 11 Kar98, 12 AWM, 13 knife.
        void BindParts(Transform root, int id)
        {
            gun = root;
            boundId = id;
            optic = root.GetComponent<WeaponADS>()?.SightReference;
            feed.Clear();
            action.Clear();
            belt.Clear();
            foreach (var mesh in root.GetComponentsInChildren<MeshRenderer>())
            {
                if (!mesh.enabled || mesh.transform == root)
                    continue;
                string name = mesh.name;
                if (name.StartsWith("Optic") || name.StartsWith("Glass") || mesh.transform.childCount > 0)
                    continue;
                if (name == "LMG2_Bullets")
                {
                    belt.Set(mesh);
                    continue;
                }
                var size = mesh.localBounds.size;
                var t = mesh.transform;
                var scale = t.lossyScale;
                float longest = Vector3.Scale(size, scale).magnitude / Mathf.Max(.001f, Mathf.Abs(root.lossyScale.x));
                if (id == 2 || id == 5 || id == 11)
                {
                    if (name.EndsWith(id == 2 && name.StartsWith("Pistol_02_C") ? "_3" : "_2"))
                        action.Set(mesh);
                }
                else
                {
                    if (id <= 1 && name.EndsWith("_2") || id is 3 or 4 or 9 or 10 or 12 && name.EndsWith("_4") || id is 6 or 7 && name.EndsWith("_3"))
                        action.Set(mesh);
                    else if (name.EndsWith(id <= 1 ? "_5" : id == 9 ? "_3" : "_2") && longest > .075f && longest < .39f)
                        feed.Set(mesh);
                }
            }
        }

        // Keep the weapon on its sight line and solve both arms to the same grip frame.
        Quaternion authoredGrip;
        Vector3 savedScale;
        Transform optic;
        public float aim;
        void Place(Transform root, Vector3 position, Quaternion rotation, float scale)
        {
            savedScale = root.localScale;
            var size = root.lossyScale;
            root.localScale = Vector3.Scale(savedScale,new Vector3(scale/size.x,scale/size.y,scale/size.z));
            root.SetPositionAndRotation(position,rotation);
        }

        Quaternion Palm(Vector3 direction, Vector3 normal) => rifle ? rifle.Palm(direction,normal)
            : Quaternion.LookRotation(Vector3.ProjectOnPlane(normal,direction),direction);

        void ReadyPose(Transform root, int id, bool fp)
        {
            var frame = fp && viewFrame ? viewFrame : actor;
            var center = fp ? frame.position : (upper.position+swordArm.position)*.5f;
            var pos = fp ? Hip(id) : id < 3 ? new Vector3(.026f,-.01f,.335f) : new Vector3(.12f,-.078f,.19f);
            var rot = fp ? Quaternion.Euler(id <= 3 ? -2.5f : -1, id == 5 ? 5 : 2,0) : Quaternion.identity;
            // Match the pitch applied to the replicated chest by PlayerMovement.
            var facing = frame.rotation;
            if (!fp && pitchFrame)
            {
                float pitch = Mathf.DeltaAngle(0,pitchFrame.localEulerAngles.x);
                facing *= Quaternion.Euler(Mathf.Clamp(pitch,-60,60),0,0);
            }
            Place(root,center+facing*pos,facing*rot,fp ? 1 : .85f);
            if (!fp || aim <= 0) return;
            // Solve optical alignment in weapon space after normalizing the scale.
            var sight = optic ? root.InverseTransformPoint(optic.position) : new Vector3(0,.082f,0);
            var aligned = optic ? Quaternion.Inverse(optic.rotation)*root.rotation : Quaternion.identity;
            var target = Vector3.forward*(pos.z+sight.z) - aligned*sight;
            root.SetPositionAndRotation(center+frame.rotation*Vector3.Lerp(pos,target,aim),
                frame.rotation*Quaternion.Slerp(rot,aligned,aim));
        }

        void BladePose(Transform root, float t, bool reverse, bool fp)
        {
            Cut(t,reverse,fp,out var point,out var turn,out float twist);
            var frame = fp && viewFrame ? viewFrame : actor;
            if (!fp && chest)
            {
                chestBase = chest.localRotation;
                chest.rotation = Quaternion.AngleAxis(twist,actor.up)*chest.rotation;
                twisted = true;
            }
            var center = fp ? frame.position : (upper.position+swordArm.position)*.5f;
            var target = center+frame.rotation*point;
            var orientation = frame.rotation*turn;
            Place(root,target,orientation,fp ? .93f : .85f);
            var wrist = target + orientation*new Vector3(.022f,-.036f,-.063f);
            var grasp = orientation*(rifle ? Palm(new Vector3(fp ? -1.1f : -.82f,0,fp ? .35f : .65f),Vector3.left) : authoredGrip);
            if (fp && rifle)
            {
                // Anchor the detached view-arm behind the lens. Keep a bent elbow even
                // at full extension, so the cuff doesn't sit directly in front of the fist.
                sleeveBase = swordArm.localPosition;
                shifted = true;
                float foreLength = Vector3.Distance(right.position,right.parent.position);
                float upperLength = Vector3.Distance(right.parent.position,swordArm.position);
                var inward = new Vector3(-.79f + point.x,.96f,.82f).normalized;
                var shoulderToElbow = new Vector3(-.2f,.24f,.92f).normalized;
                swordArm.position = wrist - frame.rotation*(inward*foreLength+shoulderToElbow*upperLength);
            }
            Solve(right,wrist,grasp,frame.rotation*new Vector3(.8f,-1,-.5f));
            if (fp)
            {
                upper.rotation = Quaternion.AngleAxis(76,frame.right)*upper.rotation;
                if (rifle)
                {
                    // The FP sleeve is detached. Slide its hidden base by the residual after
                    // solving, keeping bone lengths intact and the handle inside the fist.
                    rifle.Curl(false,1,0,true);
                    swordArm.position += target - orientation*Vector3.up*(.035f*.93f) - rifle.GripCenter;
                }
            }
            else Solve(hand,center+frame.rotation*new Vector3(-.19f,-.19f,.19f-twist*.002f),
                frame.rotation*Palm(Vector3.forward,Vector3.right),frame.rotation*new Vector3(-1,-1,-.3f));
            root.SetPositionAndRotation(target,orientation);
            if (rifle)
            {
                rifle.Curl(true,.54f,0);
                if (!fp)
                {
                    rifle.Curl(false,1,0,true);
                    var delta = target - orientation*Vector3.up*(.035f*.85f) - rifle.GripCenter;
                    Solve(right,right.position+delta,grasp,frame.rotation*new Vector3(.8f,-1,-.5f));
                    root.SetPositionAndRotation(target,orientation);
                }
            }
        }

        void RiflePose(Transform root, int id, float t, float elapsed, bool fp, bool sentinelRig, bool dry, int count, bool alternate)
        {
            if (rifle) rifle.Engage();
            rifleActive = true;
            // Legacy world models have no weighted finger rig. Preserve the wrist
            // axes authored on their weapon sockets while sharing the same weapon pose.
            if (!rifle) authoredGrip = Quaternion.Inverse(root.rotation)*right.rotation;
            savedGunPosition = root.localPosition;
            savedGunRotation = root.localRotation;
            swordBase = swordArm.localRotation;
            rightForeBase = right.parent.localRotation;
            if (id == 13)
            {
                BladePose(root,Mathf.Clamp01(elapsed/.3f),alternate,fp);
                return;
            }
            ReadyPose(root,id,fp);
            var pattern = WeaponHandling.Get(id);
            float lift = fp ? Pulse(t, 0, .16f, .70f, .96f) : Pulse(t, 0, .19f, .76f, 1);
            float remove = Pulse(t, .12f, .27f, .49f, .665f);
            float seat = Pulse(t, .645f, .669f, .68f, .709f);
            float settle = Pulse(t, .665f, .689f, .704f, .765f);
            float travel = Pulse(t, .09f, .32f, .395f, .59f);
            float contact = Pulse(t, .015f, .28f, .72f, .95f);
            float grasp = Pulse(t, .26f, .365f, .69f, .78f);
            var stance = root.rotation;
            var liftPath = fp ? new Vector3(.041f,.058f,.044f) : new Vector3(-.05f,.025f,.025f);
            if (fp && id == 5) liftPath += new Vector3(-.044f,.058f,.026f);
            if (fp && id == 11) liftPath += new Vector3(.055f,-.046f,.08f);
            if (fp && id == 10) liftPath += new Vector3(-.04f,.048f,.105f);
            if (fp && id == 2) liftPath += new Vector3(-.018f,.002f,.035f);
            // Keep the action low and right. Let the magazine clear the bottom edge before seating.
            var accent = fp ? new Vector3(.013f * remove, -.025f * travel, .009f * travel) : Vector3.zero;
            var offset = root.TransformVector(liftPath * lift + accent + Vector3.up * (.009f * settle));
            // Relax the roll when the magazine clears, then brace for insertion.
            float clearance = fp && id == 10 ? 3f : 0;
            var turn = Quaternion.Euler((fp ? pattern.pitch : pattern.pitch * .67f) + 3 * remove - 2 * settle,
                (fp ? pattern.yaw : -8) + clearance + 4 * travel, (fp ? pattern.roll : id == 8 ? -37 : pattern.roll * .85f) + 7 * remove - 3 * settle);
            root.SetPositionAndRotation(root.position + offset, root.rotation * Quaternion.Slerp(Quaternion.identity, turn, lift));
            // The free hand goes to the belt while the discarded magazine falls independently.
            // Sample directly from reload time so observers can join mid-animation.
            const float eject = .135f;
            bool detachable = id is not (2 or 5 or 10 or 11);
            if (detachable && t >= eject && t < .41f)
                feed.DropMagazine(root, (t - eject) * 2.4f);
            if (detachable && t >= eject && t < .28f)
                feed.Conceal();
            float draw = Ease(.302f, .56f, t);
            float insert = Ease(.578f, .665f, t);
            var pocket = new Vector3(-.143f, fp ? -.284f : -.352f, -.125f);
            var align = new Vector3(0, -.098f, -.004f);
            var path = Vector3.Lerp(Vector3.Lerp(pocket, align, draw), Vector3.zero, insert);
            path.x -= .047f * Mathf.Sin(Mathf.PI * draw);
            path.y += .008f * seat;
            float cant = 24 * (1 - draw) - 6 * Mathf.Sin(Mathf.PI * draw);
            float angle = pattern.rock * Pulse(t, .35f, .53f, .586f, .666f);
            cant += angle;
            path.z -= .0023f * angle;
            if (id == 10)
            {
                // Withdraw the box with the hanging belt, then lay the links across the feed tray.
                action.Move(root,Vector3.back*.066f*Pulse(t,.81f,.86f,.87f,.915f),Vector3.up,0);

                var box = new Vector3(-.11f,-.24f,-.055f) * Pulse(t,.135f,.30f,.46f,.665f);
                path = box;
                cant = 0;
                belt.Move(root, box, Vector3.forward, 0);
                contact = Pulse(t,.01f,.126f,.84f,.98f);
                grasp = Pulse(t,.08f,.145f,.66f,.73f);
            }
            var magTurn = Quaternion.AngleAxis(cant, Vector3.right);
            var mag = feed.Center(root, new Vector3(0, -.05f, .15f)) + path;
            if ((t >= eject && detachable) || id == 10)
                feed.Move(root, path, Vector3.right, cant);
            var gunPosition = root.position;
            var gunRotation = root.rotation;
            float size = Mathf.Abs(right.lossyScale.x / root.lossyScale.x);
            float palm = size * (sentinelRig ? .062f : .098f);
            var rear = new Vector3(.033f, -.012f, -.011f - palm * .74f);
            if (id < 3) rear += new Vector3(-.01f,.015f,sentinelRig ? .054f : .028f);
            var front = new Vector3(-.046f,.005f,pattern.reach);
            if (id < 3) front = rear + new Vector3(-.067f,-.026f,.012f);
            if (id is 3 or 4) front += new Vector3(.008f,-.015f,.018f);
            if (id is 7 or 12) front += new Vector3(.006f,-.012f,-.034f);
            // Bring the fingers up the exposed side of the fresh magazine, then clear the well.
            float wrap = fp ? Pulse(t, .28f, .43f, .57f, .67f) : 0;
            var magazine = mag + magTurn * new Vector3((id == 6 ? -.077f : -.038f) - .011f * wrap,
                -.013f + (sentinelRig ? .053f : .032f) * wrap,
                (fp && sentinelRig ? .012f : fp ? .033f : .052f) - palm + .01f * wrap);
            var support = Vector3.Lerp(front, magazine, contact);
            support.x -= .043f * Mathf.Sin(contact * Mathf.PI);
            support.y -= .038f * Mathf.Sin(contact * Mathf.PI);
            var leftGrip = Quaternion.Slerp(
                id < 3 ? Palm(new Vector3(.24f,-.43f,1),Vector3.right) :
                Palm(new Vector3(.72f, 0, .72f), Vector3.up),
                magTurn * Palm(new Vector3(.13f, .22f, 1), Vector3.right), contact);
            float bolt = Pulse(t,.736f,.807f,.819f,.887f);
            float cycle = t < 0 ? Pulse(elapsed,.095f,.26f,.33f,.54f) : 0;
            if (id == 2)
            {
                float open = Pulse(t,.07f,.158f,.71f,.776f);
                action.Move(root,new Vector3(-.058f*open,0,0),Vector3.forward,
                    t < 0 ? 60*Ease(0,.12f,elapsed)*(1-Ease(.12f,.18f,elapsed)) : 120*Pulse(t,.21f,.56f,.71f,.78f));
                var socket = new Vector3(-.083f,.085f,.052f-palm);
                var loader = new Vector3(-.13f,-.19f,-.09f)*Pulse(t,.21f,.345f,.407f,.605f);
                support = Vector3.Lerp(front,socket+loader,open);
                grasp = Pulse(t,.32f,.43f,.60f,.69f);
                if (t >= .345f && t < .62f)
                    PresentRound(root,id,new Vector3(-.058f,.097f,.054f)+loader,Quaternion.identity);
            }
            else if (id == 5 || id == 11)
            {
                bool pump = id == 5;
                float pull = t < 0 ? cycle : pump ? bolt : Pulse(t,.055f,.15f,.733f,.86f);
                action.Move(root,Vector3.back*((pump?.10f:.089f)*pull),Vector3.forward,pump ? 0 : -47*pull);
                float progress = Mathf.InverseLerp(.17f,.71f,t)*count;
                float fetch = Mathf.Sin(Mathf.PI*Mathf.Repeat(progress,1));
                float load = Pulse(t,.02f,.153f,.71f,.81f);
                var port = new Vector3(pump ? -.033f : -.048f,pump ? -.052f : .037f,(pump ? .195f : .154f)-palm);
                // Angle the wrist in from the side so the cuff stays clear of the open receiver.
                if (!pump && fp && !sentinelRig) port += new Vector3(-.046f,-.041f,.018f);
                var arc = pump ? new Vector3(-.065f,-.134f,-.095f) : new Vector3(-.078f,.024f,-.018f);
                support = Vector3.Lerp(front,port+arc*fetch,load);
                if (pump) support.z += (.335f - palm - front.z - .10f * pull) * (1 - load);
                else support = Vector3.Lerp(support,new Vector3(-.064f,.023f,.122f-.089f*pull),bolt);
                if (t >= .17f && t < .71f && Mathf.Repeat(progress,1) > .38f)
                {
                    var point = new Vector3(-.012f,pump ? -.03f : .068f,pump ? .18f : .14f);
                    PresentRound(root,id,Vector3.Lerp(point+arc*fetch,support+new Vector3(pump ? .021f : .037f,pump ? .022f : .039f,palm),fetch),Quaternion.Euler(0,-12*fetch,0));
                }
                contact = load;
                grasp = load*(.5f+.36f*fetch);
                leftGrip = Quaternion.Slerp(Palm(new Vector3(.72f,0,.72f),Vector3.up),
                    pump ? Palm(Vector3.forward,Vector3.up) : Palm(new Vector3(.62f,.33f,1),Vector3.right),load);
            }
            else if (id == 10)
            {
                float links = Pulse(t,.66f,.74f,.835f,.97f);
                support = Vector3.Lerp(support,new Vector3(-.105f+.074f*Ease(.73f,.84f,t),.065f,.11f-palm),links);
            }
            else if (id != 8)
            {
                if (id <= 1)
                    action.Move(root, Vector3.back * .035f * (t < 0 ? Pulse(elapsed,0,.026f,.034f,.09f) : dry ? bolt : 0),Vector3.forward,0);
                if ((id is 3 or 4 or 6 or 7 or 9) && (dry || id == 9 || id == 4))
                    action.Move(root,Vector3.back * .056f * bolt,Vector3.up,0);
                if (id == 12)
                {
                    float pull = t < 0 ? cycle : bolt;
                    action.Move(root,Vector3.back*.085f*pull,Vector3.forward,-45*pull);
                }
                if (dry || id == 9 || id == 4 || id == 12)
                {
                    float rack = Pulse(t,.682f,.743f,.858f,.962f);
                    var latch = action.Center(root,new Vector3(0,.063f,.102f)) + new Vector3(-.034f,.009f,-palm);
                    if (id <= 1) latch += new Vector3(-.027f,-.058f,.032f);
                    support = Vector3.Lerp(support,latch,rack);
                    leftGrip = Quaternion.Slerp(leftGrip,Palm(Vector3.forward,id <= 1 ? Vector3.right : Vector3.down),rack);
                    grasp += .46f*rack;
                }
            }
            else
            {
                // Unwrap the support hand after seating, brush the receiver and reacquire the fore-end.
                float release = Pulse(t, .69f, .765f, .775f, .845f);
                float tap = Pulse(t, .765f, .825f, .843f, .945f);
                support += new Vector3(-.055f, .008f, .009f) * release;
                support = Vector3.Lerp(support, new Vector3(-.063f, -.009f, .109f - palm), tap);
                leftGrip = Quaternion.Slerp(leftGrip, Palm(new Vector3(.1f, .55f, 1), Vector3.right), tap);
            }
            Solve(hand, root.TransformPoint(support), gunRotation * leftGrip, stance * new Vector3(-.28f - .19f * contact, -1, -.28f));
            Solve(right, root.TransformPoint(rear), gunRotation * (rifle ? Palm(new Vector3(id <= 2 ? -.18f : 0, .09f, 1), Vector3.left) : authoredGrip), stance * new Vector3(.62f, -1, -.87f));
            // The holder is a child of the right wrist, so compensate for the solved rotation.
            root.SetPositionAndRotation(gunPosition, gunRotation);
            if (!rifle) return;
            rifle.Curl(false, id <= 2 ? (sentinelRig ? 1.12f : 1f) : .92f, Pulse(elapsed, 0, .025f, .055f, .15f));
            float curl = Mathf.Lerp(.78f, .15f, contact) + grasp * .69f;
            if (id == 5) curl -= .21f*contact;
            if (id == 6) curl -= .14f*grasp;
            if (id <= 2) curl += .16f*(1-contact);
            if (id is 3 or 4 or 9) curl += .09f*(1-contact);
            if (id == 8) curl -= .15f * Pulse(t,.76f,.81f,.835f,.92f);
            rifle.Curl(true, Mathf.Clamp(curl,.09f,.96f), 0);
        }

        void Solve(Transform wrist, Vector3 goal, Quaternion orientation, Vector3 elbowHint)
        {
            Transform elbow = wrist.parent, shoulder = elbow.parent;
            Vector3 a = shoulder.position, b = elbow.position, c = wrist.position;
            float arm = Vector3.Distance(a, b), forearm = Vector3.Distance(b, c);
            Vector3 ray = goal - a;
            if (arm < .001f || forearm < .001f || ray.sqrMagnitude < .000001f)
                return;
            float distance = Mathf.Clamp(ray.magnitude, Mathf.Abs(arm - forearm) + .002f, (arm + forearm) * .982f);
            Vector3 axis = ray.normalized;
            Vector3 bend = Vector3.ProjectOnPlane(elbowHint, axis);
            if (bend.sqrMagnitude < .001f)
                bend = Vector3.ProjectOnPlane(b - a, axis);
            float along = (arm * arm - forearm * forearm + distance * distance) / (2 * distance);
            var toElbow = axis * along + bend.normalized * Mathf.Sqrt(Mathf.Max(0, arm * arm - along * along));
            shoulder.rotation = Quaternion.FromToRotation(b - a, toElbow) * shoulder.rotation;
            var toWrist = axis * distance - toElbow;
            elbow.rotation = Quaternion.FromToRotation(wrist.position - elbow.position, toWrist) * elbow.rotation;
            wrist.rotation = rifle ? rifle.LimitWrist(orientation, toWrist) : orientation;
        }

        public void Sample(Transform root, int id, float t, bool dry, int count, float elapsed, bool alternate, bool fp, bool sentinelRig)
        {
            if (!upper || !fore || !hand || !right)
                return;
            if (id < 0 || id > 13 || !swordArm) return;
            Restore();
            if (gun != root || boundId != id || feed.Stale || action.Stale)
                BindParts(root, id);
            h = hand.localRotation;
            f = fore.localRotation;
            u = upper.localRotation;
            r = right.localRotation;
            posed = true;
            RiflePose(root,id,WeaponHandling.Get(id).Phase(t),elapsed,fp,sentinelRig,dry,count,alternate);
        }
    }

    sealed class Part
    {
        MeshRenderer mesh;
        MeshRenderer spent;
        MeshFilter spentFilter;
        MeshRenderer source;
        MaterialPropertyBlock properties;
        bool concealed;
        public void Conceal()
        {
            if (!mesh || mesh.forceRenderingOff) return;
            concealed = true;
            mesh.forceRenderingOff = true;
        }
        public void DropMagazine(Transform root, float seconds)
        {
            if (!mesh) return;
            // Only a visual copy. Never clone scripts, collisions or inventory objects.
            if (!spent || source != mesh)
            {
                if (!mesh.TryGetComponent<MeshFilter>(out var filter)) return;
                if (!spent)
                {
                    var go = new GameObject("SpentMagazine");
                    spentFilter = go.AddComponent<MeshFilter>();
                    spent = go.AddComponent<MeshRenderer>();
                    properties = new MaterialPropertyBlock();
                }
                source = mesh;
                spent.transform.SetParent(mesh.transform.parent, false);
                spentFilter.sharedMesh = filter.sharedMesh;
                spent.sharedMaterials = mesh.sharedMaterials;
                spent.shadowCastingMode = mesh.shadowCastingMode;
                spent.renderingLayerMask = mesh.renderingLayerMask;
            }
            spent.gameObject.layer = mesh.gameObject.layer;
            mesh.GetPropertyBlock(properties);
            spent.SetPropertyBlock(properties);
            var tr = spent.transform;
            tr.localScale = mesh.transform.localScale;
            var center = mesh.transform.TransformPoint(mesh.localBounds.center);
            float loose = Ease(.055f, .15f, seconds);
            tr.rotation = Quaternion.AngleAxis(-185 * seconds * loose, root.right) * mesh.transform.rotation;
            tr.position = center - tr.TransformVector(mesh.localBounds.center)
                + root.TransformVector(new Vector3(.06f * seconds, -.64f * seconds, .09f * seconds))
                + Vector3.down * (4.905f * seconds * seconds);
            spent.enabled = true;
        }
        Vector3 position;
        Quaternion rotation;
        bool moved, assigned;
        public bool Stale => assigned && (!mesh || !mesh.enabled || !mesh.gameObject.activeInHierarchy);
        public void Set(MeshRenderer value)
        {
            mesh = value;
            assigned = true;
        }
        public void Clear()
        {
            mesh = null;
            assigned = false;
        }
        public Vector3 Center(Transform root, Vector3 fallback) => mesh ? root.InverseTransformPoint(mesh.transform.TransformPoint(mesh.localBounds.center)) : fallback;
        public void Move(Transform root, Vector3 offset, Vector3 axis, float degrees)
        {
            if (!mesh)
                return;
            var t = mesh.transform;
            position = t.localPosition;
            rotation = t.localRotation;
            moved = true;
            var center = t.TransformPoint(mesh.localBounds.center);
            t.rotation = Quaternion.AngleAxis(degrees, root.TransformDirection(axis)) * t.rotation;
            t.position += center - t.TransformPoint(mesh.localBounds.center) + root.TransformVector(offset);
        }
        public void Restore()
        {
            if (spent) spent.enabled = false;
            if (concealed && mesh) mesh.forceRenderingOff = false;
            concealed = false;
            if (moved && mesh)
                mesh.transform.SetLocalPositionAndRotation(position, rotation);
            moved = false;
        }
    }
}

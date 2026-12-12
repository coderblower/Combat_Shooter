# Unity diye Professional Combat Shooting Game banano (Standoff 2 / Critical Ops style)

> Ei guide ta tomar screencast dekhe banano. Video te ja ja ache sob ekhane cover kora hoyeche: **Main Lobby → Loading → Capture the Flag match → FPS gameplay → HUD, Minimap, Kill feed**.
> Tumi Flutter/mobile developer, tai mobile-first approach rakhchi (Android/iOS), kintu PC build o same project theke hobe.

---

## 0. Video theke ki ki dekhlam (Feature breakdown)

| # | Video te ja ache | Game feature | Ei guide er section |
|---|---|---|---|
| 1 | Soldier character, "SEASON 1", Daily Reward, Missions (Kill 3 enemies, Win 1 match) | Main menu + Battle Pass + Daily mission | §11 |
| 2 | JOIN LOBBY / CREATE LOBBY / RANDOM / PLAY, "Player 1818" | Multiplayer matchmaking + lobby | §10 |
| 3 | "Loading…" / "Loading match" | Scene async loading | §11.3 |
| 4 | Mediterranean/Middle-eastern town map, crates, ladders, container | Level design (CS-style small arena) | §9 |
| 5 | First-person gun with scope/red-dot, arms visible | FPS viewmodel + weapon system | §5, §6 |
| 6 | Crosshair (gap-style) | Dynamic crosshair | §8.3 |
| 7 | Muzzle flash + sparks on shooting | VFX | §7 |
| 8 | Bottom-right: `24 \| 90` ammo, weapon slots 1/2, G = grenade, R = reload | Ammo/reload/weapon switch HUD | §8 |
| 9 | Bottom-left: `+100` health, `50` armor | Health + Armor system | §5.3 |
| 10 | Top-left circular minimap, Pause/Tab | Minimap | §8.5 |
| 11 | Top-center: blue flag 0 · timer 03:51 · red flag 0 | Team CTF score + match timer | §10.4 |
| 12 | Left chat/feed: "Player joined the match", "X 🔫 Y" | Kill feed + event feed | §8.4 |
| 13 | "CAPTURE THE FLAG" objective text | Objective announcer | §10.4 |
| 14 | Blue flag in world with ring | Flag object | §10.4 |

> **Note:** Original game er asset (model, icon, map, logo) copy korba na. Copyright issue hobe. Ei guide e structure/mechanics shikhbe, asset nijer ba free/licensed use korba (§12).

---

## 1. Technology decision (kon tool kon kaje)

| Kaj | Recommended | Keno |
|---|---|---|
| Engine | **Unity 6 LTS** (ba 2022.3 LTS) | Stable, mobile support valo |
| Render Pipeline | **URP (Universal RP)** | Mobile e fast, shader graph ache |
| Input | **Input System package** + On-Screen Controls | Mobile touch + PC keyboard ek project e |
| Character | `CharacterController` (shuru te) | Simple, stable, FPS er jonno enough |
| Camera | Cinemachine (optional) | Shake, recoil smoothing |
| Multiplayer | **Netcode for GameObjects (NGO)** + Unity Relay + Lobby | Unity er official, free tier ache |
| Alternative net | Photon Fusion 2 / Mirror | Fast-paced shooter e Fusion bhalo, kintu learning curve beshi |
| AI (bots) | `NavMesh` (AI Navigation package) | Offline mode + empty lobby fill |
| UI | **uGUI** (Canvas) ba UI Toolkit | uGUI beshi tutorial pabe |
| Animation | Animator + Animation Rigging | Weapon/arm animation |
| Audio | Audio Mixer | Gun, footsteps, music alada volume |
| Backend (optional) | Unity Gaming Services (Auth, Cloud Save, Economy) | Season/Reward/Inventory |

**Beginner advice:** Prothome **single-player + bots** version banao (§1–§9). Gameplay "feel" valo na hole multiplayer kore labh nei. Tarpor networking (§10) add korba.

---

## 2. Project setup (Day 1)

### 2.1 Create project
1. Unity Hub → New Project → **Universal 3D (URP)** template.
2. Project name: `CombatStrike` (jekono).
3. Version control: `git init` + Unity `.gitignore` + **Git LFS** (model/texture er jonno).

### 2.2 Packages install (Window → Package Manager)
- Input System
- Cinemachine
- AI Navigation
- ProBuilder (map blockout er jonno)
- TextMeshPro
- Netcode for GameObjects, Multiplayer Tools, Relay, Lobby, Authentication (§10 e lagbe)
- Post Processing ta URP te built-in (Volume).

### 2.3 Player Settings
- **Android:** Minimum API 26+, IL2CPP, ARM64, Graphics API = Vulkan + GLES3.
- Color Space = Linear (low-end device e problem hole Gamma).
- Fixed Timestep = `0.02` (default), physics layers sajiye nao (nicher table).

### 2.4 Layers & Tags
| Layer | Use |
|---|---|
| `Player` | Local/remote player body |
| `Enemy` | Bot/enemy |
| `Hitbox` | Head/Body/Limb colliders |
| `Environment` | Wall, floor |
| `Pickup` | Flag, ammo |
| `ViewModel` | Gun + arms (alada camera te render) |

### 2.5 Folder structure
```
Assets/
├─ _Project/
│  ├─ Art/            (Models, Textures, Materials, Animations)
│  ├─ Audio/          (SFX, Music, Mixers)
│  ├─ Prefabs/        (Player, Weapons, VFX, UI, Flag)
│  ├─ Scenes/         (Boot, MainMenu, Map_Town01)
│  ├─ ScriptableObjects/ (Weapons, GameModes, Maps)
│  ├─ Scripts/
│  │   ├─ Core/       (GameManager, ServiceLocator, Pooling)
│  │   ├─ Player/     (Movement, Look, Health)
│  │   ├─ Weapons/    (Weapon, WeaponData, Recoil)
│  │   ├─ AI/         (Bot)
│  │   ├─ Modes/      (CaptureTheFlag, MatchTimer)
│  │   ├─ Network/    (Lobby, Relay, NetPlayer)
│  │   └─ UI/         (HUD, Minimap, KillFeed, Menu)
│  └─ Settings/       (URP assets, Input Actions)
└─ ThirdParty/
```

### 2.6 Scene plan
- `Boot` → services init, then loads `MainMenu`
- `MainMenu` → lobby UI (3D soldier + city background, jevabe video te)
- `Map_Town01` → actual match

---

## 3. Architecture (professional vabe sajano)

Beginner ra shob kichu ek `Player.cs` e likhe. Professional project e responsibility bhag kora thake:

```
Player (root prefab)
├─ PlayerInput           → input read kore, kono logic na
├─ PlayerMotor           → move, jump, crouch, gravity
├─ PlayerLook            → mouse/touch look + recoil apply
├─ PlayerHealth          → HP, armor, damage, death  (IDamageable)
├─ WeaponHolder          → weapon switch, current weapon
│   └─ Weapon (x N)      → fire, reload, ammo
├─ Hitboxes              → Head / Body / Legs colliders
└─ ViewModel camera      → gun render
```

**Rules:**
- **Data ScriptableObject e**, logic MonoBehaviour e. (Weapon stats badle code chuite hoy na.)
- **Event use koro** (`Action<int>`), UI direct player ke reference na kore event suney.
- Singleton kom use koro; `GameManager` ar `Pool` er moto 2-3 ta thakle thik ache.
- Beshi `Update()` e `Find`/`GetComponent` korba na. `Awake()` e cache koro.

---

## 4. Input System setup

`Assets/_Project/Settings/PlayerControls.inputactions` create koro, Action Map = `Gameplay`:

| Action | Type | PC Binding | Mobile |
|---|---|---|---|
| Move | Value (Vector2) | WASD | Left On-Screen Stick |
| Look | Value (Vector2) | Mouse Delta | Right screen swipe area |
| Fire | Button | LMB | Fire button (right) |
| Jump | Button | Space | Jump button |
| Crouch | Button | Ctrl | Crouch button |
| Reload | Button | R | Reload button |
| Grenade | Button | G | Grenade button |
| Aim | Button | RMB | Aim button |
| Slot1 / Slot2 | Button | 1 / 2 | Weapon icon tap |
| Scoreboard | Button | Tab | Tab icon |

Inspector theke **Generate C# Class** tick dao → `PlayerControls` class paben.

```csharp
// PlayerInputHandler.cs
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerInputHandler : MonoBehaviour
{
    PlayerControls controls;

    public Vector2 Move { get; private set; }
    public Vector2 Look { get; private set; }
    public bool FireHeld { get; private set; }
    public bool JumpPressed { get; private set; }
    public bool ReloadPressed { get; private set; }

    void Awake()
    {
        controls = new PlayerControls();
        controls.Gameplay.Move.performed += c => Move = c.ReadValue<Vector2>();
        controls.Gameplay.Move.canceled  += _ => Move = Vector2.zero;
        controls.Gameplay.Look.performed += c => Look = c.ReadValue<Vector2>();
        controls.Gameplay.Look.canceled  += _ => Look = Vector2.zero;
        controls.Gameplay.Fire.started   += _ => FireHeld = true;
        controls.Gameplay.Fire.canceled  += _ => FireHeld = false;
        controls.Gameplay.Jump.performed += _ => JumpPressed = true;
        controls.Gameplay.Reload.performed += _ => ReloadPressed = true;
    }

    void OnEnable()  => controls.Enable();
    void OnDisable() => controls.Disable();

    // Frame er sheshe call koro, jate one-shot flag reset hoy
    void LateUpdate() { JumpPressed = false; ReloadPressed = false; }
}
```

---

## 5. Player (FPS Controller)

### 5.1 Hierarchy
```
Player (CharacterController, PlayerMotor, PlayerHealth, PlayerInputHandler)
└─ CameraRoot (PlayerLook)            ← pitch ekhane ghure
   ├─ Main Camera                     ← world dekhe
   └─ ViewModelCamera (Layer: ViewModel only, Depth higher)
      └─ WeaponHolder
         └─ AK_Prefab (arms + gun)
```
> **ViewModel camera keno?** Gun wall er vitore dhuke jay na, ar gun er FOV (60) alada rakha jay jate world FOV (75–90) er sathe gun distort na hoy. URP te ViewModelCamera ke **Overlay** camera banao, Main Camera er **Camera Stack** e add koro.

### 5.2 Movement
```csharp
// PlayerMotor.cs
using UnityEngine;

[RequireComponent(typeof(CharacterController))]
public class PlayerMotor : MonoBehaviour
{
    [Header("Speed")]
    public float walkSpeed = 5f;
    public float crouchSpeed = 2.5f;
    public float jumpHeight = 1.2f;
    public float gravity = -22f;

    [Header("Crouch")]
    public float standHeight = 1.8f;
    public float crouchHeight = 1.1f;

    CharacterController cc;
    PlayerInputHandler input;
    Vector3 velocity;
    bool crouching;

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        input = GetComponent<PlayerInputHandler>();
    }

    void Update()
    {
        bool grounded = cc.isGrounded;
        if (grounded && velocity.y < 0f) velocity.y = -2f;

        float speed = crouching ? crouchSpeed : walkSpeed;
        Vector3 dir = transform.right * input.Move.x + transform.forward * input.Move.y;
        cc.Move(dir * speed * Time.deltaTime);

        if (input.JumpPressed && grounded)
            velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);

        velocity.y += gravity * Time.deltaTime;
        cc.Move(velocity * Time.deltaTime);
    }

    public void SetCrouch(bool value)
    {
        crouching = value;
        cc.height = value ? crouchHeight : standHeight;
        cc.center = new Vector3(0, cc.height / 2f, 0);
    }

    // Accuracy er jonno Weapon eta pore
    public float CurrentSpeed01 =>
        Mathf.Clamp01(new Vector3(cc.velocity.x, 0, cc.velocity.z).magnitude / walkSpeed);
    public bool IsGrounded => cc.isGrounded;
}
```

### 5.3 Look (+ recoil apply)
```csharp
// PlayerLook.cs
using UnityEngine;

public class PlayerLook : MonoBehaviour
{
    public Transform cameraRoot;          // pitch ekhane
    public float sensitivity = 0.12f;     // mobile e touch delta, PC te mouse delta
    public float maxPitch = 85f;

    PlayerInputHandler input;
    float pitch;                          // player er nijer look
    Vector2 recoil;                       // x=yaw, y=pitch (gun er kick)

    void Awake() => input = GetComponent<PlayerInputHandler>();

    void LateUpdate()
    {
        Vector2 look = input.Look * sensitivity;
        pitch = Mathf.Clamp(pitch - look.y, -maxPitch, maxPitch);
        transform.Rotate(Vector3.up * look.x);

        // recoil dhire dhire fire hoye jay (recovery)
        recoil = Vector2.Lerp(recoil, Vector2.zero, 8f * Time.deltaTime);
        cameraRoot.localRotation = Quaternion.Euler(pitch - recoil.y, recoil.x, 0);
    }

    public void AddRecoil(float up, float side) => recoil += new Vector2(side, up);
}
```

### 5.4 Health + Armor (video te `+100` ar `50`)
```csharp
// IDamageable.cs
public interface IDamageable
{
    void TakeDamage(float amount, HitZone zone, GameObject attacker);
}
public enum HitZone { Body, Head, Limb }
```

```csharp
// PlayerHealth.cs
using System;
using UnityEngine;

public class PlayerHealth : MonoBehaviour, IDamageable
{
    public int maxHealth = 100;
    public int maxArmor  = 100;

    public int Health { get; private set; }
    public int Armor  { get; private set; }
    public bool IsDead => Health <= 0;

    public event Action<int, int> OnStatsChanged;           // health, armor
    public event Action<GameObject, GameObject> OnDied;     // victim, killer

    void Awake() { Health = maxHealth; Armor = 50; }        // video te armor 50

    public void TakeDamage(float amount, HitZone zone, GameObject attacker)
    {
        if (IsDead) return;

        // Zone multiplier
        float mult = zone switch { HitZone.Head => 2.5f, HitZone.Limb => 0.75f, _ => 1f };
        float dmg = amount * mult;

        // Armor: damage er 50% absorb kore (head e armor kaj kore na, jodi helmet na thake)
        if (Armor > 0 && zone != HitZone.Head)
        {
            float absorbed = Mathf.Min(Armor, dmg * 0.5f);
            Armor -= Mathf.CeilToInt(absorbed);
            dmg   -= absorbed;
        }

        Health = Mathf.Max(0, Health - Mathf.CeilToInt(dmg));
        OnStatsChanged?.Invoke(Health, Armor);

        if (IsDead) OnDied?.Invoke(gameObject, attacker);
    }

    public void Respawn(Vector3 pos, Quaternion rot)
    {
        var cc = GetComponent<CharacterController>();
        cc.enabled = false;
        transform.SetPositionAndRotation(pos, rot);
        cc.enabled = true;
        Health = maxHealth; Armor = 50;
        OnStatsChanged?.Invoke(Health, Armor);
    }
}
```

### 5.5 Hitbox (headshot)
Player model er bone e (Head, Spine, Arms, Legs) chhoto `Collider` lagao, layer = `Hitbox`, ar ei script:
```csharp
// Hitbox.cs
using UnityEngine;
public class Hitbox : MonoBehaviour
{
    public HitZone zone;
    public IDamageable owner;
    void Awake() => owner = GetComponentInParent<IDamageable>();
}
```

---

## 6. Weapon system (game er sobcheye important part)

### 6.1 WeaponData (ScriptableObject)
Right-click → Create → Weapons → WeaponData. Ekta AK, ekta Pistol, ekta SMG... eksathe data diye.

```csharp
// WeaponData.cs
using UnityEngine;

public enum FireMode { Auto, Semi, Burst }

[CreateAssetMenu(menuName = "Weapons/WeaponData")]
public class WeaponData : ScriptableObject
{
    [Header("Info")]
    public string weaponName = "AR-1";
    public Sprite icon;                       // HUD slot icon
    public FireMode fireMode = FireMode.Auto;

    [Header("Damage")]
    public float damage = 28f;
    public float range = 80f;
    public AnimationCurve damageFalloff = AnimationCurve.Linear(0, 1, 1, 0.6f);

    [Header("Fire")]
    public float roundsPerMinute = 650f;
    public int magazineSize = 30;
    public int reserveAmmo = 90;              // video: 24 | 90
    public float reloadTime = 2.2f;

    [Header("Accuracy (degree)")]
    public float baseSpread = 0.4f;
    public float moveSpread = 2.0f;           // cholar somoy beshi
    public float airSpread = 4.0f;
    public float spreadPerShot = 0.25f;
    public float maxSpread = 5f;
    public float spreadRecovery = 6f;

    [Header("Recoil")]
    public Vector2[] recoilPattern;           // per-shot (side, up); loop kore
    public float recoilUp = 0.9f;
    public float recoilSideRandom = 0.35f;

    [Header("FX")]
    public AudioClip fireSfx;
    public AudioClip reloadSfx;
    public AudioClip emptySfx;
    public GameObject muzzleFlashPrefab;
    public GameObject impactPrefab;           // sparks/dust
    public GameObject bulletDecal;
}
```

### 6.2 Weapon (hitscan)
```csharp
// Weapon.cs
using System;
using System.Collections;
using UnityEngine;

public class Weapon : MonoBehaviour
{
    public WeaponData data;
    public Transform muzzle;
    public Animator animator;               // Fire, Reload, Draw triggers
    public AudioSource audioSource;

    // runtime
    public int Mag { get; private set; }
    public int Reserve { get; private set; }
    public bool IsReloading { get; private set; }

    public event Action<int, int> OnAmmoChanged;

    float nextFireTime, currentSpread;
    int shotIndex;

    Camera cam;
    PlayerLook look;
    PlayerMotor motor;
    GameObject owner;

    public void Init(Camera cam, PlayerLook look, PlayerMotor motor, GameObject owner)
    {
        this.cam = cam; this.look = look; this.motor = motor; this.owner = owner;
        Mag = data.magazineSize; Reserve = data.reserveAmmo;
        OnAmmoChanged?.Invoke(Mag, Reserve);
    }

    void OnEnable()
    {
        IsReloading = false;
        animator?.SetTrigger("Draw");
        OnAmmoChanged?.Invoke(Mag, Reserve);
    }

    void Update()
    {
        // spread dhire dhire kome
        float target = BaseSpread();
        currentSpread = Mathf.MoveTowards(currentSpread, target, data.spreadRecovery * Time.deltaTime);
        if (Time.time - nextFireTime > 0.35f) shotIndex = 0;   // recoil pattern reset
    }

    float BaseSpread()
    {
        float s = data.baseSpread;
        if (!motor.IsGrounded) s += data.airSpread;
        else s += data.moveSpread * motor.CurrentSpeed01;
        return s;
    }

    public void TryFire(bool pressedThisFrame, bool held)
    {
        if (IsReloading) return;
        bool wants = data.fireMode == FireMode.Auto ? held : pressedThisFrame;
        if (!wants || Time.time < nextFireTime) return;

        if (Mag <= 0) { audioSource.PlayOneShot(data.emptySfx); nextFireTime = Time.time + 0.25f; return; }

        Fire();
    }

    void Fire()
    {
        nextFireTime = Time.time + 60f / data.roundsPerMinute;
        Mag--;
        OnAmmoChanged?.Invoke(Mag, Reserve);

        // 1) Spread soho direction
        currentSpread = Mathf.Min(currentSpread + data.spreadPerShot, data.maxSpread);
        Vector3 dir = cam.transform.forward;
        dir = Quaternion.AngleAxis(UnityEngine.Random.Range(-currentSpread, currentSpread), cam.transform.up) *
              Quaternion.AngleAxis(UnityEngine.Random.Range(-currentSpread, currentSpread), cam.transform.right) * dir;

        // 2) Raycast (nijer body bad diye)
        if (Physics.Raycast(cam.transform.position, dir, out RaycastHit hit, data.range, HitMask, QueryTriggerInteraction.Ignore))
        {
            float falloff = data.damageFalloff.Evaluate(hit.distance / data.range);
            var hb = hit.collider.GetComponent<Hitbox>();
            if (hb != null && hb.owner != null)
            {
                hb.owner.TakeDamage(data.damage * falloff, hb.zone, owner);
                HitMarker.Show(hb.zone == HitZone.Head);          // UI e hit marker
            }
            else SpawnImpact(hit);
        }

        // 3) Recoil
        Vector2 r = data.recoilPattern.Length > 0
            ? data.recoilPattern[shotIndex % data.recoilPattern.Length]
            : new Vector2(UnityEngine.Random.Range(-data.recoilSideRandom, data.recoilSideRandom), data.recoilUp);
        look.AddRecoil(r.y, r.x);
        shotIndex++;

        // 4) FX
        animator?.SetTrigger("Fire");
        audioSource.PlayOneShot(data.fireSfx);
        if (data.muzzleFlashPrefab) Pool.Spawn(data.muzzleFlashPrefab, muzzle.position, muzzle.rotation, 0.08f, muzzle);
        if (Mag == 0 && Reserve > 0) StartCoroutine(ReloadRoutine());   // auto reload
    }

    static readonly int HitMask = ~LayerMask.GetMask("Player", "ViewModel");  // nijeke hit na kora

    void SpawnImpact(RaycastHit hit)
    {
        if (data.impactPrefab)
            Pool.Spawn(data.impactPrefab, hit.point, Quaternion.LookRotation(hit.normal), 1.5f);
        if (data.bulletDecal)
            Pool.Spawn(data.bulletDecal, hit.point + hit.normal * 0.01f,
                       Quaternion.LookRotation(-hit.normal), 8f, hit.collider.transform);
    }

    public void Reload()
    {
        if (IsReloading || Mag == data.magazineSize || Reserve <= 0) return;
        StartCoroutine(ReloadRoutine());
    }

    IEnumerator ReloadRoutine()
    {
        IsReloading = true;
        animator?.SetTrigger("Reload");
        audioSource.PlayOneShot(data.reloadSfx);
        yield return new WaitForSeconds(data.reloadTime);

        int needed = data.magazineSize - Mag;
        int taken = Mathf.Min(needed, Reserve);
        Mag += taken; Reserve -= taken;
        IsReloading = false;
        OnAmmoChanged?.Invoke(Mag, Reserve);
    }

    void OnDisable() { StopAllCoroutines(); IsReloading = false; }
}
```

> `HitMarker` ar `Pool` ke §7 ar §8 e banabo.

### 6.3 WeaponHolder (switch + grenade slot)
```csharp
// WeaponHolder.cs
using UnityEngine;

public class WeaponHolder : MonoBehaviour
{
    public Weapon[] slots;              // 0 = primary, 1 = pistol
    public int Current { get; private set; }
    public Weapon Active => slots[Current];

    PlayerInputHandler input;
    public event System.Action<Weapon> OnWeaponChanged;

    void Awake() => input = GetComponentInParent<PlayerInputHandler>();

    void Start()
    {
        var cam = Camera.main;
        var look = GetComponentInParent<PlayerLook>();
        var motor = GetComponentInParent<PlayerMotor>();
        foreach (var w in slots) w.Init(cam, look, motor, transform.root.gameObject);
        Equip(0);
    }

    void Update()
    {
        if (input.ReloadPressed) Active.Reload();
        // Fire: aro vlo hoy jodi Input class e FirePressedThisFrame thake. Ekhane held diye simple rakhlam.
        Active.TryFire(UnityEngine.InputSystem.Mouse.current != null &&
                       UnityEngine.InputSystem.Mouse.current.leftButton.wasPressedThisFrame, input.FireHeld);
    }

    public void Equip(int i)
    {
        Current = Mathf.Clamp(i, 0, slots.Length - 1);
        for (int k = 0; k < slots.Length; k++) slots[k].gameObject.SetActive(k == Current);
        OnWeaponChanged?.Invoke(Active);
    }
}
```
> Production e `PlayerInputHandler` e `FirePressed` flag add kore nio (Jump er moto). Ekhane code chhoto rakhar jonno Mouse direct use korechi; mobile e eta kaj korbe na, tai oi flag-ta add kora **must**.

### 6.4 Weapon model & animation
- Free/paid FPS arms + gun pack use koro (§12).
- Animator Controller states: `Idle`, `Walk`, `Fire`, `Reload`, `Draw`, `Aim`.
- **Weapon sway + bob** (code diye procedural, animation er theke lightweight):
```csharp
// WeaponSway.cs
using UnityEngine;
public class WeaponSway : MonoBehaviour
{
    public float swayAmount = 0.02f, smooth = 8f, bobSpeed = 9f, bobAmount = 0.015f;
    PlayerInputHandler input; PlayerMotor motor; Vector3 startPos;
    void Awake() { input = GetComponentInParent<PlayerInputHandler>(); motor = GetComponentInParent<PlayerMotor>(); startPos = transform.localPosition; }
    void Update()
    {
        Vector3 sway = new Vector3(-input.Look.x, -input.Look.y, 0) * swayAmount * 0.1f;
        Vector3 bob = Vector3.zero;
        if (motor.IsGrounded && motor.CurrentSpeed01 > 0.1f)
            bob = new Vector3(Mathf.Cos(Time.time * bobSpeed * 0.5f), Mathf.Sin(Time.time * bobSpeed), 0) * bobAmount * motor.CurrentSpeed01;
        transform.localPosition = Vector3.Lerp(transform.localPosition, startPos + sway + bob, smooth * Time.deltaTime);
    }
}
```

---

## 7. VFX, Audio ar Object Pooling

### 7.1 Object Pool (Instantiate/Destroy korba na, GC spike hoy)
```csharp
// Pool.cs
using System.Collections.Generic;
using UnityEngine;

public static class Pool
{
    static readonly Dictionary<GameObject, Queue<GameObject>> pools = new();
    static readonly Dictionary<GameObject, GameObject> origin = new();

    public static GameObject Spawn(GameObject prefab, Vector3 pos, Quaternion rot, float life = 0f, Transform parent = null)
    {
        if (!pools.TryGetValue(prefab, out var q)) pools[prefab] = q = new Queue<GameObject>();
        GameObject go = q.Count > 0 ? q.Dequeue() : Object.Instantiate(prefab);
        origin[go] = prefab;
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(pos, rot);
        go.SetActive(true);
        if (life > 0f)
        {
            var ar = go.GetComponent<AutoRelease>() ?? go.AddComponent<AutoRelease>();
            ar.Begin(life);
        }
        return go;
    }

    public static void Release(GameObject go)
    {
        go.SetActive(false);
        go.transform.SetParent(null);
        if (origin.TryGetValue(go, out var prefab)) pools[prefab].Enqueue(go);
    }
}
```
```csharp
// AutoRelease.cs  -- prottek pooled VFX prefab e eta lagao
using System.Collections;
using UnityEngine;
public class AutoRelease : MonoBehaviour
{
    public void Begin(float t) { StopAllCoroutines(); StartCoroutine(Run(t)); }
    IEnumerator Run(float t) { yield return new WaitForSeconds(t); Pool.Release(gameObject); }
}
```

### 7.2 VFX list (video te ja dekhechi)
| Effect | Kivabe |
|---|---|
| Muzzle flash | Particle System: 1 ta flash quad + sparks, 0.05s, additive material, gun muzzle e parent |
| Bullet impact | Dust puff + sparks (surface onujayi: concrete/metal/wood) |
| Bullet decal | URP Decal Projector (ba chhoto quad) |
| Tracer | `LineRenderer` ba stretched particle, 0.05s |
| Shell eject | Particle System with mesh (bullet casing) |
| Smoke/dust ambient | Large soft particles (video er background dust er jonno) |

**Surface-based impact:** Collider er `PhysicMaterial` / tag dekhe alada prefab spawn koro (`SurfaceType` enum + dictionary).

### 7.3 Audio
- Gun fire: 3–4 variation, pitch random `0.95–1.05`.
- **Audio Mixer** group: `Master → SFX, Music, UI, Voice`.
- 3D footsteps: surface onujayi (sand/metal/wood).
- Mobile e `AudioSource` beshi na, max ~24 voice.

---

## 8. HUD / UI (video er screen er moto)

### 8.1 Canvas layout (Reference Resolution 1920×1080, Scale With Screen Size, Match 0.5)
```
Canvas_HUD
├─ TopLeft:   Minimap (circle) + Pause icon
├─ TopCenter: Flag score  [blue 0] 03:51 [red 0]
├─ Left:      KillFeed (vertical layout, newest bottom)
├─ Center:    Crosshair + HitMarker + ObjectiveText ("CAPTURE THE FLAG")
├─ BottomLeft: Health "+100" + bar,  Armor "50" + bar
├─ BottomRight: Ammo "24 | 90", Weapon slot icons (1, 2), G-grenade, R-reload
└─ Mobile controls: MoveStick (left), LookArea (right), FireButton, JumpButton...
```
**Safe Area script** lagiye notch phone handle koro.

### 8.2 HUD binding
```csharp
// HudController.cs
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class HudController : MonoBehaviour
{
    [Header("Refs")]
    public PlayerHealth health;
    public WeaponHolder holder;

    [Header("UI")]
    public TMP_Text healthText, armorText, ammoText;
    public Image healthBar, armorBar;
    public Image[] slotIcons;

    void OnEnable()
    {
        health.OnStatsChanged += UpdateStats;
        holder.OnWeaponChanged += BindWeapon;
        UpdateStats(health.Health, health.Armor);
    }
    void OnDisable()
    {
        health.OnStatsChanged -= UpdateStats;
        holder.OnWeaponChanged -= BindWeapon;
    }

    Weapon bound;
    void BindWeapon(Weapon w)
    {
        if (bound) bound.OnAmmoChanged -= UpdateAmmo;
        bound = w;
        bound.OnAmmoChanged += UpdateAmmo;
        UpdateAmmo(w.Mag, w.Reserve);
    }

    void UpdateStats(int hp, int armor)
    {
        healthText.text = "+" + hp;
        armorText.text  = armor.ToString();
        healthBar.fillAmount = hp / (float)health.maxHealth;
        armorBar.fillAmount  = armor / (float)health.maxArmor;
    }

    void UpdateAmmo(int mag, int reserve)
    {
        // video style: 24 | 90
        ammoText.text = $"<size=120%>{mag}</size> <color=#888>|</color> {reserve}";
    }
}
```

### 8.3 Dynamic Crosshair (4-line gap style)
- 4 ta chhoto `Image` (up/down/left/right), center theke `gap` pixel dure.
- `gap = baseGap + weapon.currentSpread * k` (spread barle gap barbe).
- Weapon e `public float CurrentSpread => currentSpread;` expose koro.

### 8.4 Kill Feed + Event Feed
```csharp
// KillFeed.cs
using TMPro;
using UnityEngine;

public class KillFeed : MonoBehaviour
{
    public static KillFeed I;
    public TMP_Text entryPrefab;
    public Transform container;
    public float lifetime = 5f;
    public int maxEntries = 6;

    void Awake() => I = this;

    public void Kill(string killer, string victim, Color killerColor, Color victimColor)
    {
        string k = $"<color=#{ColorUtility.ToHtmlStringRGB(killerColor)}>{killer}</color>";
        string v = $"<color=#{ColorUtility.ToHtmlStringRGB(victimColor)}>{victim}</color>";
        Push($"{k}  ⌖  {v}");           // ⌖ er jaygay gun icon sprite use korte paro (TMP sprite asset)
    }

    public void Message(string text) => Push(text);   // "Player 5529 Joined the match"

    void Push(string text)
    {
        var t = Instantiate(entryPrefab, container);   // chhoto UI, pool korte paro
        t.text = text;
        if (container.childCount > maxEntries) Destroy(container.GetChild(0).gameObject);
        Destroy(t.gameObject, lifetime);
    }
}
```

### 8.5 Minimap (circular)
1. Notun **Camera** `MinimapCam`: Orthographic, top-down (rotation X=90), Culling Mask = sudhu `Minimap` layer + Environment.
2. **Render Texture** 256×256 create kore camera er Target Texture e dao.
3. UI → **Raw Image** + circular **Mask** (Image sprite = circle, `Mask` component).
4. Camera ke player er upor follow koro:
```csharp
// MinimapFollow.cs
using UnityEngine;
public class MinimapFollow : MonoBehaviour
{
    public Transform target; public float height = 40f; public bool rotateWithPlayer = true;
    void LateUpdate()
    {
        transform.position = target.position + Vector3.up * height;
        transform.rotation = Quaternion.Euler(90, rotateWithPlayer ? target.eulerAngles.y : 0, 0);
    }
}
```
5. Teammate/flag/enemy er jonno chhoto colored **icon (quad/sprite)** player er upor `Minimap` layer e rakho. Wall er shape er jonno map er simplified "minimap mesh" (flat grey blocks) alada layer e banate paro. Video te thik ei style (grey block + blue dot).

### 8.6 Hit marker + Damage indicator
- `HitMarker.Show(bool headshot)` → crosshair er upor X-icon 0.1s dekhao (headshot hole red).
- Damage indicator: jar theke damage ashlo tar direction e screen edge e red arrow (attacker position → player er local angle).
- Low HP e screen e red vignette (Post Processing Volume weight).

---

## 9. Level / Map design (video er moto town map)

### 9.1 Blockout first (ProBuilder)
- Prothome **grey box** diye layout banao. Art pore.
- Rules:
  - Map ta chhoto-majhari (CS-style), 2–3 main lane + ekta mid.
  - **Verticality:** ladder, rooftop, stairs (video te ladder ache).
  - **Cover:** crate, barrel, container, low wall.
  - **Sightline** boro khola jayga kom rakho; choke point rakho.
  - Team spawn duto dike, flag base spawn er kache.
- Playtest koro, tarpor art.

### 9.2 Art pass (Mediterranean/desert town look)
- Modular building kit (sand-colored walls, blue doors/windows, wood beams).
- **Baked lighting** use koro (mobile e realtime shadow cost beshi): Lightmaps + Light Probes + Reflection Probe.
- Skybox: bright blue sky, soft clouds. Fog (light dust) for depth, video te dust haze ache.
- Props: crate, barrel, ladder, container, pallet.
- **Static batching** + **GPU instancing** on, textures atlas kore draw call kom rakho.

### 9.3 Occlusion & LOD
- **Occlusion Culling** bake koro (Window → Rendering → Occlusion Culling).
- Prop/character e LOD Group (LOD0/LOD1/LOD2).

---

## 10. Game Mode, Bots, ar Multiplayer

### 10.1 Match flow (state machine)
```
Warmup → Countdown → InProgress → RoundEnd/MatchEnd → Results → Back to Menu
```
```csharp
// MatchManager.cs
using System;
using UnityEngine;

public enum MatchState { Warmup, InProgress, Ended }

public class MatchManager : MonoBehaviour
{
    public static MatchManager I;
    public float matchLength = 240f;        // 04:00 (video: 03:51 ...)
    public int scoreToWin = 3;
    public MatchState State { get; private set; } = MatchState.Warmup;
    public float TimeLeft { get; private set; }
    public int BlueScore { get; private set; }
    public int RedScore  { get; private set; }

    public event Action<int, int> OnScoreChanged;
    public event Action<MatchState> OnStateChanged;

    void Awake() => I = this;
    void Start() { TimeLeft = matchLength; SetState(MatchState.InProgress); }

    void Update()
    {
        if (State != MatchState.InProgress) return;
        TimeLeft -= Time.deltaTime;
        if (TimeLeft <= 0f) End();
    }

    public void AddScore(Team t)
    {
        if (t == Team.Blue) BlueScore++; else RedScore++;
        OnScoreChanged?.Invoke(BlueScore, RedScore);
        if (BlueScore >= scoreToWin || RedScore >= scoreToWin) End();
    }

    void End() => SetState(MatchState.Ended);
    void SetState(MatchState s) { State = s; OnStateChanged?.Invoke(s); }
}

public enum Team { Blue, Red }
```
Timer UI: `string.Format("{0:00}:{1:00}", (int)t / 60, (int)t % 60)`.

### 10.2 Respawn
- Death → 3s killcam/spectate → team spawn point e random respawn → **2s spawn protection**.
- Spawn point select: enemy theke jeta sobcheye dure (distance check) seta nao.

### 10.3 Bots (offline + lobby fill)
`NavMeshAgent` diye simple state machine: **Patrol → Chase → Attack → Cover**.
```csharp
// Bot.cs
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent), typeof(PlayerHealth))]
public class Bot : MonoBehaviour
{
    public Transform eye;
    public float viewDistance = 40f, fov = 110f, fireRange = 25f;
    public float reactionTime = 0.4f, accuracy = 0.6f, damage = 14f;
    public float fireInterval = 0.15f;

    enum S { Patrol, Chase, Attack }
    S state;
    NavMeshAgent agent;
    Transform target;
    float nextShot, seenAt;
    PlayerHealth hp;

    void Awake() { agent = GetComponent<NavMeshAgent>(); hp = GetComponent<PlayerHealth>(); }

    void Update()
    {
        if (hp.IsDead) { agent.isStopped = true; return; }
        if (target == null || !CanSee(target)) target = FindTarget();

        if (target == null) { state = S.Patrol; Patrol(); return; }

        float d = Vector3.Distance(transform.position, target.position);
        if (Time.time - seenAt < reactionTime) return;   // human-er moto delay
        state = d > fireRange ? S.Chase : S.Attack;

        if (state == S.Chase) { agent.isStopped = false; agent.SetDestination(target.position); }
        else
        {
            agent.isStopped = true;
            Vector3 flat = target.position - transform.position; flat.y = 0;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(flat), 8f * Time.deltaTime);
            Shoot();
        }
    }

    void Patrol()
    {
        if (!agent.hasPath || agent.remainingDistance < 1f)
            if (NavMesh.SamplePosition(transform.position + Random.insideUnitSphere * 25f, out var h, 25f, NavMesh.AllAreas))
                agent.SetDestination(h.position);
    }

    Transform FindTarget()
    {
        foreach (var p in FindObjectsOfType<PlayerHealth>())      // production e cached list use koro
        {
            if (p == hp || p.IsDead) continue;
            if (CanSee(p.transform)) { seenAt = Time.time; return p.transform; }
        }
        return null;
    }

    bool CanSee(Transform t)
    {
        Vector3 to = (t.position + Vector3.up * 1.4f) - eye.position;
        if (to.magnitude > viewDistance) return false;
        if (Vector3.Angle(eye.forward, to) > fov * 0.5f) return false;
        return Physics.Raycast(eye.position, to.normalized, out var hit, viewDistance) &&
               hit.transform.root == t.root;
    }

    void Shoot()
    {
        if (Time.time < nextShot) return;
        nextShot = Time.time + fireInterval;
        if (Random.value < accuracy)
            target.GetComponent<IDamageable>()?.TakeDamage(damage, HitZone.Body, gameObject);
        // + muzzle flash/sound spawn korte bhulo na
    }
}
```
**Difficulty:** `reactionTime`, `accuracy`, `damage` change kore Easy/Normal/Hard.

### 10.4 Capture The Flag (video er mode)
Rules (simple version):
1. Duto flag: Blue base, Red base.
2. Enemy flag e dhukle pick up hoy (carrier slow/gun lock korte paro).
3. Nijer base e nile **+1 score** (nijer flag base e thakte hobe).
4. Carrier mara gele flag drop; 10s por auto return; teammate touch korle instant return.

```csharp
// Flag.cs
using UnityEngine;

public class Flag : MonoBehaviour
{
    public Team team;
    public Transform homePoint;
    public float autoReturnTime = 10f;

    public PlayerHealth Carrier { get; private set; }
    public bool AtHome => Carrier == null && Vector3.Distance(transform.position, homePoint.position) < 0.1f;
    float droppedAt;

    void Update()
    {
        if (Carrier != null)
        {
            transform.position = Carrier.transform.position + Vector3.up * 2.2f;   // pithe/matha-r upor
            return;
        }
        if (!AtHome && Time.time - droppedAt > autoReturnTime) Return();
    }

    void OnTriggerEnter(Collider other)
    {
        var p = other.GetComponentInParent<PlayerTeam>();
        if (p == null || Carrier != null) return;

        if (p.team != team)                      // enemy flag uthalo
        {
            Carrier = p.GetComponent<PlayerHealth>();
            Carrier.OnDied += HandleCarrierDied;
        }
        else if (!AtHome) Return();              // teammate flag return korlo
    }

    void HandleCarrierDied(GameObject v, GameObject k) => Drop();

    public void Drop()
    {
        if (Carrier != null) Carrier.OnDied -= HandleCarrierDied;
        Carrier = null; droppedAt = Time.time;
    }

    public void Return()
    {
        Drop();
        transform.position = homePoint.position;
    }

    public void Captured() { Return(); }
}

public class PlayerTeam : MonoBehaviour { public Team team; }
```
Capture zone (base trigger):
```csharp
// FlagBase.cs
using UnityEngine;
public class FlagBase : MonoBehaviour
{
    public Team team; public Flag ownFlag; public Flag enemyFlag;
    void OnTriggerEnter(Collider other)
    {
        var pt = other.GetComponentInParent<PlayerTeam>();
        if (pt == null || pt.team != team) return;
        if (enemyFlag.Carrier != null && enemyFlag.Carrier.gameObject == pt.gameObject && ownFlag.AtHome)
        {
            enemyFlag.Captured();
            MatchManager.I.AddScore(team);
            KillFeed.I.Message($"{team} team captured the flag!");
        }
    }
}
```
Flag er upor **ring effect** (video te blue ring) = chhoto particle/decal + `Minimap` layer e icon.

### 10.5 Multiplayer (Netcode for GameObjects + Relay + Lobby)

**Shuru korar age bujhe nao:**
- Shooter e **server-authoritative** hit detection lagbe (cheater ke rukhte). Client "ami shoot korlam" pathay, server raycast kore damage dey.
- Client prediction + reconciliation, lag compensation — eta advanced. Prothome sob kichu **Host-client** (ekjon player host) diye shuru koro. Competitive game hole dedicated server (Unity Multiplay/own VPS) lagbe.

**Flow (video er "Create Lobby / Join Lobby / Random / Play" er jonno):**
```
Authenticate (anonymous) → Create/Join Lobby (Unity Lobby) → Relay allocation → NGO StartHost/StartClient → Load map scene (NetworkManager.SceneManager)
```
```csharp
// GameLobby.cs (sankhipto)
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport.Relay;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Lobbies;
using Unity.Services.Lobbies.Models;
using Unity.Services.Relay;
using UnityEngine;

public class GameLobby : MonoBehaviour
{
    Lobby current;

    public async Task Init()
    {
        await UnityServices.InitializeAsync();
        if (!AuthenticationService.Instance.IsSignedIn)
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
    }

    public async Task CreateLobby(string name, int maxPlayers = 10)
    {
        var alloc = await RelayService.Instance.CreateAllocationAsync(maxPlayers - 1);
        string joinCode = await RelayService.Instance.GetJoinCodeAsync(alloc.AllocationId);

        current = await CreateLobbyInternal(name, maxPlayers, joinCode);

        NetworkManager.Singleton.GetComponent<UnityTransport>()
            .SetRelayServerData(new RelayServerData(alloc, "dtls"));
        NetworkManager.Singleton.StartHost();
    }

    async Task<Lobby> CreateLobbyInternal(string name, int max, string joinCode)
    {
        var opt = new CreateLobbyOptions
        {
            Data = new() { { "joinCode", new DataObject(DataObject.VisibilityOptions.Member, joinCode) } }
        };
        return await Unity.Services.Lobbies.LobbyService.Instance.CreateLobbyAsync(name, max, opt);
    }

    public async Task QuickJoin()      // "RANDOM" + PLAY
    {
        current = await Unity.Services.Lobbies.LobbyService.Instance.QuickJoinLobbyAsync();
        string code = current.Data["joinCode"].Value;
        var alloc = await RelayService.Instance.JoinAllocationAsync(code);
        NetworkManager.Singleton.GetComponent<UnityTransport>()
            .SetRelayServerData(new RelayServerData(alloc, "dtls"));
        NetworkManager.Singleton.StartClient();
    }
}
```
> Class er nam `GameLobby` rakhchi jate Unity er `LobbyService` er sathe clash na kore. Package version onujayi API ektu alada hote pare, official docs check koro.

**Networked shooting (server authoritative):**
```csharp
// NetWeaponFire.cs (concept)
using Unity.Netcode;
using UnityEngine;

public class NetWeaponFire : NetworkBehaviour
{
    public WeaponData data;
    public Transform camTransform;

    // Local player fire button chape
    public void RequestFire()
    {
        if (!IsOwner) return;
        FireServerRpc(camTransform.position, camTransform.forward);
        // local e instant muzzle flash/sound dekhao (prediction)
    }

    [ServerRpc]
    void FireServerRpc(Vector3 origin, Vector3 dir, ServerRpcParams p = default)
    {
        // Server verify: ammo, fire rate, origin player er kache kina
        if (Physics.Raycast(origin, dir, out var hit, data.range))
        {
            var hb = hit.collider.GetComponent<Hitbox>();
            if (hb?.owner != null) hb.owner.TakeDamage(data.damage, hb.zone, gameObject);
        }
        FireFxClientRpc(origin, dir);   // onno player der ke FX dekhao
    }

    [ClientRpc]
    void FireFxClientRpc(Vector3 origin, Vector3 dir) { /* tracer + sound shobai dekhbe */ }
}
```
Netcode er jonno anno must-do:
- Player prefab e `NetworkObject`, `NetworkTransform` (ba `ClientNetworkTransform` owner-authoritative movement er jonno shuru te), `NetworkAnimator`.
- Health, ammo, flag state = `NetworkVariable<>`.
- Kill feed/score = server theke ClientRpc.
- Test: Multiplayer Play Mode (Window → Multiplayer) diye ek editor e multiple player.

---

## 11. Menu, Loading, Progression

### 11.1 Main Menu (video er prothom screen)
- 3D scene: soldier model idle animation + city background + soft dust particle + depth of field.
- UI: `ARSENAL` (green), `PLAY` (yellow), `JOIN LOBBY`, `CREATE LOBBY`, mode dropdown (`RANDOM`), player name, loadout icons (weapon + armor), top-right currency (`1250`), Daily reward, Season progress, Missions list.

### 11.2 Arsenal (loadout)
- `WeaponData` list theke grid, select korle 3D preview rotate.
- Selected weapon ID `PlayerPrefs`/Cloud Save e save.
- Skins = alada material set.

### 11.3 Loading screen
```csharp
// SceneLoader.cs
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class SceneLoader : MonoBehaviour
{
    public CanvasGroup loadingUI; public Slider bar;
    public void Load(string scene) => StartCoroutine(Run(scene));
    IEnumerator Run(string scene)
    {
        loadingUI.alpha = 1;
        var op = SceneManager.LoadSceneAsync(scene);
        op.allowSceneActivation = false;
        while (op.progress < 0.9f) { bar.value = op.progress / 0.9f; yield return null; }
        bar.value = 1; yield return new WaitForSeconds(0.3f);
        op.allowSceneActivation = true;
    }
}
```
(Networked game e `NetworkManager.Singleton.SceneManager.LoadScene(...)` use koro.)

### 11.4 Progression / Season / Missions
- **Missions:** `Mission` ScriptableObject (type: KillEnemies/WinMatch/PlayMatch, target, reward). Gameplay event e progress update, Cloud Save/PlayerPrefs e store.
- **Battle Pass (Season 1, level 1/28, 31/200 XP):** XP table + reward track.
- **Currency:** Unity Economy ba nijer backend (Firebase/Supabase). Tumi Flutter/web jano, tai REST API backend o banate paro.

---

## 12. Assets kothay pabe (legal vabe)

| Ki | Kothay |
|---|---|
| FPS arms + weapons | Unity Asset Store (search: "FPS weapons pack"), Sketchfab (CC license check), Synty, Kenney (CC0) |
| Characters | Mixamo (free rig + animation), Asset Store military pack |
| Environment | Synty "Polygon" kits, Kenney, Quaternius, ProBuilder diye nijer |
| Textures | Poly Haven, ambientCG (CC0) |
| SFX | freesound.org, Sonniss GDC bundle, Asset Store |
| Music | Incompetech, Pixabay Audio |
| UI icons | game-icons.net, Kenney UI pack, nijer Figma design |
| VFX | Asset Store (Cartoon FX Remaster free), Unity VFX Graph samples |

**Dhor:** Standoff 2 / Critical Ops er model, UI icon, logo, map copy korle copyright violation. Nijer game er nam, UI style, art direction alada rakho.

---

## 13. Mobile optimization checklist

- [ ] Target: **60 FPS** mid-range, **30 FPS** low-end (Application.targetFrameRate = 60).
- [ ] Draw calls < 150, Triangles < 300k per frame.
- [ ] Texture: ASTC compression, max 1024 (character/gun 2048).
- [ ] Realtime shadow: shudhu main directional light, distance 30–40m, 1 cascade.
- [ ] Baked lighting + light probes.
- [ ] Post Processing halka (Bloom light, Vignette). SSAO off.
- [ ] Particle: max particles kom, overdraw dekho.
- [ ] Pooling shob jaygay (bullet impact, FX, UI entry).
- [ ] `Update()` e `Find`, LINQ, string concat avoid. (`TMP.SetText` use koro garbage kom).
- [ ] Profiler (Deep Profile off), Frame Debugger, Memory Profiler diye check.
- [ ] Graphics quality Low/Med/High option diye dao.
- [ ] Test **real device e**, editor e na.
- [ ] Build size: Addressables ba compressed textures, unused asset strip.

---

## 14. "Game feel" / Juice (professional ar amateur er parthokko ekhane)

- Camera **FOV kick** (sprint/shoot), light **screen shake** shooting e.
- **Hit marker sound** + headshot ding.
- Footstep sound + camera bob (halka).
- **Spread/recoil** consistent o learnable (pattern based).
- **Damage feedback:** red flash, directional indicator, controller/mobile haptic (`Handheld.Vibrate()`).
- **Muzzle light:** 0.05s er jonno point light flash (mobile e baked/fake glow dekhao).
- Reload e animation + sound sync.
- Kill confirm sound + score popup.
- Smooth UI transitions (DOTween/LeanTween free).

---

## 15. Mobile touch controls

- **Left stick:** `OnScreenStick` (Input System) → `<Gamepad>/leftStick` e bind.
- **Look:** right half er ekta transparent `Image` e touch delta pore `Look` action e pathao. (Simple script: `Touchscreen.current.touches` theke delta, sensitivity slider shoho.)
- **Fire button:** `OnScreenButton`, holder Auto weapon e held. Duto fire button (left+right) rakhle comfortable.
- **Customize HUD layout:** player button position/size set korte pare, `PlayerPrefs` e save.
- **Aim assist (halka):** crosshair er kache enemy thakle sensitivity kom korano.

---

## 16. Step-by-step Roadmap (kon order e korba)

| Week | Goal | Output |
|---|---|---|
| **1** | Project setup, URP, Input System, FPS controller (walk, jump, crouch, look) | Greybox e ghurte paro |
| **2** | Weapon system: WeaponData, hitscan, ammo, reload, recoil, spread, muzzle flash, impact | Dummy target e shoot kora jay |
| **3** | Health/armor/hitbox/headshot, HUD (health, ammo, crosshair, hit marker) | Damage + HUD kaj kore |
| **4** | Bot AI (NavMesh), respawn, kill feed | Bot er sathe fight kora jay |
| **5** | Map blockout (ProBuilder), CTF mode, timer, score, minimap | Offline CTF match complete |
| **6** | Art pass: map, character, gun models, lighting, audio, VFX | Dekhte "professional" |
| **7** | Main menu, loading, arsenal, missions/season (local save) | Menu→Match→Result loop |
| **8–9** | Networking: Auth, Lobby, Relay, NGO sync, server-authoritative shooting | 2–10 player online match |
| **10** | Mobile controls, optimization, quality settings, device testing | Android build 60 FPS |
| **11** | Polish: juice, bug fix, balance, analytics/crash reporting | Beta build |
| **12** | Closed beta, feedback, store assets (icon, screenshot) | Release candidate |

> Solo developer er jonno multiplayer + art er jonno 3–6 mash realistic. Prothome **offline vs bots** ta polish koro, tarpor online.

---

## 17. Common problems ar fix

| Problem | Karon / Fix |
|---|---|
| Gun wall er vitore dhuke jay | ViewModel camera (overlay) use koro |
| Shoot kora jaay na / nijeke hit kore | Raycast LayerMask theke `Player`/`ViewModel` bad dao |
| CharacterController slope e atke | `slopeLimit`, `stepOffset` thik koro |
| Muzzle flash lag kore | Pooling + chhoto particle + additive material |
| Mobile e look jerky | Delta ke `Time.deltaTime` diye multiply korba **na** (already per-frame delta), sensitivity alada rakho |
| Online e hit register hoy na | Server raycast e origin/dir validate koro, lag compensation pore add |
| Frame drop | Profiler, shadow/overdraw/particle dekho |
| Minimap e shob kichu dekhay | Minimap camera culling mask thik koro |

---

## 18. Learning resources

- Unity Learn: "Create with Code", "FPS Microgame" (jodio chhoto, structure bujhte kaj dey)
- Unity Docs: Input System, Netcode for GameObjects, Relay, Lobby, URP
- **Unity "Boss Room" sample** (NGO er official sample, networking architecture shekhar jonno)
- YouTube: Brackeys (basic), Dave / GameDevelopment (FPS series), Code Monkey (multiplayer, Lobby+Relay), Sebastian Lague (AI/raycast concepts)
- Free tool: **Mixamo**, **Blender** (model/animation), **Audacity** (sound)

---

## 19. Quick start checklist (aj theke shuru)

1. [ ] Unity Hub e URP project create + git init
2. [ ] Input System + Cinemachine + AI Navigation + ProBuilder install
3. [ ] `PlayerInputHandler`, `PlayerMotor`, `PlayerLook` banao → grey box e ghuro
4. [ ] `WeaponData` + `Weapon` + `Pool` → ekta cube target e shoot koro
5. [ ] `PlayerHealth` + `Hitbox` + `HudController`
6. [ ] `Bot` + `KillFeed` + `MatchManager`
7. [ ] Map blockout + CTF `Flag`/`FlagBase`
8. [ ] Menu + loading
9. [ ] Networking
10. [ ] Optimize + build

> Kono step e atke gele (code error, setup, ba kono system deep e dekhte chaile) bolo, ami oi part ta niye ar detail e, step-by-step ba full working script diye help korbo.

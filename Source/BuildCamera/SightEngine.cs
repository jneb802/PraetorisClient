using System.Collections.Generic;
using UnityEngine;

namespace PraetorisClient.BuildCameraFeature
{
    /// <summary>
    /// The build camera machine. It burns Greydwarf eyes and holds up to three Surtling cores.
    /// Players inside its radius can use the build camera while it has fuel.
    /// </summary>
    public sealed class SightEngine : MonoBehaviour, Hoverable
    {
        internal const int CoreSlots = 3;
        internal const string FuelPrefab = "GreydwarfEye";
        internal const string CorePrefab = "SurtlingCore";
        internal static readonly List<SightEngine> Instances = new List<SightEngine>();
        private static readonly int FuelKey = "praetoris_sightengine_fuel".GetStableHashCode();
        private static readonly int CoresKey = "praetoris_sightengine_cores".GetStableHashCode();
        // The lit lens and its light have the colour of the Greydwarf eyes that the machine burns.
        private static readonly Color EyeLight = new Color(0.45f, 0.85f, 1f);
        private const string AddFuelRpc = "Praetoris_SightEngineAddFuel";
        private const string AddCoreRpc = "Praetoris_SightEngineAddCore";
        private const string RemoveCoreRpc = "Praetoris_SightEngineRemoveCore";
        private const string BurnRpc = "Praetoris_SightEngineBurn";

        private ZNetView _view = null!;
        private Transform _lens = null!;
        private GameObject _fuelGlow = null!;
        private readonly GameObject[] _cores = new GameObject[CoreSlots];
        private CircleProjector? _ring;
        private Light? _light;
        private Material? _lensGlass;
        private Color _lensLitColor;
        private Color _lensLitEmission;
        private float _showRingUntil;
        private float _ringSegmentsPerMetre;
        private bool _placed;

        internal bool Placed => _placed && _view && _view.IsValid();
        internal float Fuel => Placed ? _view.GetZDO().GetFloat(FuelKey) : 0f;
        internal int Cores => Placed ? Mathf.Clamp(_view.GetZDO().GetInt(CoresKey), 0, CoreSlots) : 0;
        internal bool Powered => Fuel > 0f;
        internal float Radius => BuildCamera.BaseRadius.Value + Cores * BuildCamera.RadiusPerCore.Value;

        // Start, not Awake: the ZNetView on the same object must create its network object first.
        private void Start()
        {
            _view = GetComponent<ZNetView>();
            _lens = Utils.FindChild(transform, "SM_SightEngine_Lens");
            _fuelGlow = Utils.FindChild(transform, "SM_SightEngine_FuelGlow").gameObject;
            for (int slot = 0; slot < CoreSlots; slot++)
                _cores[slot] = Utils.FindChild(transform, "SM_SightEngine_Core_" + (slot + 1)).gameObject;
            CreateRadiusEffects();
            // A placement ghost has no network object. It shows the ring at the radius without cores.
            _placed = _view && _view.IsValid();
            if (_placed)
            {
                Instances.Add(this);
                _view.Register(AddFuelRpc, RPC_AddFuel);
                _view.Register(AddCoreRpc, RPC_AddCore);
                _view.Register(RemoveCoreRpc, RPC_RemoveCore);
                _view.Register<float>(BurnRpc, RPC_Burn);
                WearNTear wear = GetComponent<WearNTear>();
                if (wear) wear.m_onDestroyed += DropContents;
            }
            InvokeRepeating(nameof(UpdateVisual), 0f, 0.25f);
        }

        private void OnDestroy()
        {
            Instances.Remove(this);
            if (_lensGlass) Destroy(_lensGlass);
        }

        private void CreateRadiusEffects()
        {
            // Slot 1 of the lens mesh is the glass. Each machine gets its own copy so it can change the glow.
            MeshRenderer lensRenderer = _lens.GetComponent<MeshRenderer>();
            Material[] materials = lensRenderer.materials;
            if (materials.Length > 1)
            {
                _lensGlass = materials[1];
                _lensLitColor = _lensGlass.color;
                _lensLitEmission = _lensGlass.HasProperty("_EmissionColor") ? _lensGlass.GetColor("_EmissionColor") : Color.black;
            }

            Transform lightMount = Utils.FindChild(transform, "Mount_RadiusEffect");
            GameObject lightObject = new GameObject("RadiusLight");
            lightObject.transform.SetParent(lightMount, false);
            lightObject.transform.localPosition = new Vector3(0f, 0f, 0.3f);
            _light = lightObject.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.color = EyeLight;
            _light.range = 5f;
            _light.intensity = 1.6f;
            _light.shadows = LightShadows.None;
            _light.enabled = false;

            // The ground ring is the ring that wards use, at this machine's radius.
            GameObject? ward = ZNetScene.instance ? ZNetScene.instance.GetPrefab("guard_stone") : null;
            PrivateArea? area = ward ? ward!.GetComponent<PrivateArea>() : null;
            if (area == null || !area.m_areaMarker) return;
            GameObject ring = Instantiate(area.m_areaMarker.gameObject, Utils.FindChild(transform, "Mount_GroundRing"));
            ring.name = "RadiusRing";
            ring.transform.localPosition = Vector3.zero;
            ring.transform.localRotation = Quaternion.identity;
            _ring = ring.GetComponent<CircleProjector>();
            // Keep the ward's spacing between ring segments at every radius.
            _ringSegmentsPerMetre = _ring.m_nrOfSegments / Mathf.Max(1f, area.m_radius);
            SizeRing();
            ring.SetActive(false);
        }

        private void Update()
        {
            if (_placed && Powered && _lens) _lens.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 0.6f) * 18f, 0f, 0f);
        }

        private void UpdateVisual()
        {
            bool powered = Powered;
            int cores = Cores;
            if (_fuelGlow.activeSelf != powered) _fuelGlow.SetActive(powered);
            for (int slot = 0; slot < CoreSlots; slot++)
                if (_cores[slot].activeSelf != slot < cores) _cores[slot].SetActive(slot < cores);
            if (_light) _light!.enabled = powered;
            if (_lensGlass)
            {
                // Lit: the Greydwarf eye material as the game draws it. No fuel: the same material, dark.
                _lensGlass!.color = powered ? _lensLitColor : _lensLitColor * 0.08f;
                _lensGlass.SetColor("_EmissionColor", powered ? _lensLitEmission : Color.black);
            }
            if (_ring == null) return;
            bool show = !_placed || Time.time < _showRingUntil || BuildCamera.Uses(this);
            SizeRing();
            if (_ring.gameObject.activeSelf != show) _ring.gameObject.SetActive(show);
        }

        private void SizeRing()
        {
            _ring!.m_radius = Radius;
            _ring.m_nrOfSegments = Mathf.Max(8, Mathf.RoundToInt(Radius * _ringSegmentsPerMetre));
        }

        internal void ShowRing(float seconds = 0.5f)
        {
            _showRingUntil = Mathf.Max(_showRingUntil, Time.time + seconds);
        }

        internal bool Covers(Vector3 point) => Placed && Vector3.Distance(point, transform.position) <= Radius;

        internal void Burn(float seconds)
        {
            if (Placed) _view.InvokeRPC(BurnRpc, seconds);
        }

        internal bool AddFuel(Humanoid user)
        {
            if (!Placed || !PrivateArea.CheckAccess(transform.position)) return false;
            if (Fuel > BuildCamera.MaxFuel.Value - 1f) { user.Message(MessageHud.MessageType.Center, Localization.instance.Localize("$msg_cantaddmore", "$item_greydwarfeye")); return false; }
            if (!TakeItem(user, FuelPrefab)) return false;
            _view.InvokeRPC(AddFuelRpc);
            return true;
        }

        internal bool ChangeCores(Humanoid user, bool remove)
        {
            if (!Placed || !PrivateArea.CheckAccess(transform.position)) return false;
            if (remove)
            {
                if (Cores <= 0) return false;
                _view.InvokeRPC(RemoveCoreRpc);
                return true;
            }
            if (Cores >= CoreSlots) { user.Message(MessageHud.MessageType.Center, Localization.instance.Localize("$msg_cantaddmore", "$item_surtlingcore")); return false; }
            if (!TakeItem(user, CorePrefab)) return false;
            _view.InvokeRPC(AddCoreRpc);
            return true;
        }

        private static bool TakeItem(Humanoid user, string prefabName)
        {
            GameObject? prefab = ObjectDB.instance.GetItemPrefab(prefabName);
            if (!prefab) return false;
            string itemName = prefab!.GetComponent<ItemDrop>().m_itemData.m_shared.m_name;
            Inventory inventory = user.GetInventory();
            if (!inventory.HaveItem(itemName)) { user.Message(MessageHud.MessageType.Center, "$msg_outof " + itemName); return false; }
            inventory.RemoveItem(itemName, 1);
            user.Message(MessageHud.MessageType.Center, Localization.instance.Localize("$msg_fireadding", itemName));
            return true;
        }

        private void RPC_AddFuel(long sender)
        {
            if (!_view.IsOwner()) return;
            _view.GetZDO().Set(FuelKey, Mathf.Min(BuildCamera.MaxFuel.Value, Fuel + 1f));
        }

        private void RPC_AddCore(long sender)
        {
            if (!_view.IsOwner()) return;
            // Two players can add at the same time. A core over the limit goes back to the ground.
            if (Cores >= CoreSlots) { Drop(CorePrefab, 1); return; }
            _view.GetZDO().Set(CoresKey, Cores + 1);
        }

        private void RPC_RemoveCore(long sender)
        {
            if (!_view.IsOwner() || Cores <= 0) return;
            _view.GetZDO().Set(CoresKey, Cores - 1);
            Drop(CorePrefab, 1);
        }

        private void RPC_Burn(long sender, float seconds)
        {
            if (!_view.IsOwner() || seconds <= 0f) return;
            float burned = Mathf.Min(seconds, 5f) / Mathf.Max(1f, BuildCamera.SecondsPerEye.Value);
            _view.GetZDO().Set(FuelKey, Mathf.Max(0f, Fuel - burned));
        }

        private void DropContents()
        {
            if (!_view || !_view.IsValid() || !_view.IsOwner()) return;
            Drop(CorePrefab, Cores);
            Drop(FuelPrefab, Mathf.FloorToInt(Fuel));
        }

        private void Drop(string prefabName, int amount)
        {
            GameObject? prefab = ZNetScene.instance.GetPrefab(prefabName);
            if (!prefab || amount <= 0) return;
            Vector3 position = transform.position + transform.forward * 1.2f + Vector3.up * 0.8f;
            ItemDrop drop = Instantiate(prefab!, position, Quaternion.identity).GetComponent<ItemDrop>();
            drop.SetStack(amount);
        }

        public string GetHoverName() => BuildCamera.PieceName;
        public float GetHoverOffset() => 0f;
        public string GetHoverText()
        {
            if (!Placed) return "";
            ShowRing();
            string state = Powered ? "Lit" : "No fuel";
            return Localization.instance.Localize(
                $"{BuildCamera.PieceName} ({state})\n$item_greydwarfeye: {Mathf.CeilToInt(Fuel)}/{BuildCamera.MaxFuel.Value}\n$item_surtlingcore: {Cores}/{CoreSlots}\nRadius: {Radius:0.#} m\nHold a build tool and press {BuildCamera.ToggleKey.Value} to use the build camera");
        }
    }

    /// <summary>The fuel hopper and the core panel. Each is a collider on the machine that the player can use.</summary>
    public abstract class SightEnginePart : MonoBehaviour, Hoverable, Interactable
    {
        private SightEngine? _engine;
        protected SightEngine? Engine => _engine ? _engine : _engine = GetComponentInParent<SightEngine>();

        public string GetHoverName() => BuildCamera.PieceName;
        public float GetHoverOffset() => 0f;
        public abstract string GetHoverText();
        public abstract bool Interact(Humanoid user, bool hold, bool alt);
        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }

    public sealed class SightEngineFuel : SightEnginePart
    {
        public override string GetHoverText()
        {
            SightEngine? engine = Engine;
            if (engine == null || !engine.Placed) return "";
            engine.ShowRing();
            return Localization.instance.Localize(
                $"{BuildCamera.PieceName}\n$item_greydwarfeye: {Mathf.CeilToInt(engine.Fuel)}/{BuildCamera.MaxFuel.Value}\n[<color=yellow><b>$KEY_Use</b></color>] $piece_smelter_add $item_greydwarfeye");
        }

        public override bool Interact(Humanoid user, bool hold, bool alt)
        {
            SightEngine? engine = Engine;
            return !hold && engine != null && engine.AddFuel(user);
        }
    }

    public sealed class SightEngineCores : SightEnginePart
    {
        public override string GetHoverText()
        {
            SightEngine? engine = Engine;
            if (engine == null || !engine.Placed) return "";
            engine.ShowRing();
            string text = $"{BuildCamera.PieceName}\n$item_surtlingcore: {engine.Cores}/{SightEngine.CoreSlots}  (radius {engine.Radius:0.#} m)";
            if (engine.Cores < SightEngine.CoreSlots) text += "\n[<color=yellow><b>$KEY_Use</b></color>] $piece_smelter_add $item_surtlingcore";
            if (engine.Cores > 0) text += "\n[<color=yellow><b>$KEY_AltPlace + $KEY_Use</b></color>] Take one $item_surtlingcore";
            return Localization.instance.Localize(text);
        }

        public override bool Interact(Humanoid user, bool hold, bool alt)
        {
            SightEngine? engine = Engine;
            return !hold && engine != null && engine.ChangeCores(user, alt);
        }
    }
}

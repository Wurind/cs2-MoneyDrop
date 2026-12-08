using System.Drawing;
using CounterStrikeSharp.API.Modules.Config;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Memory;
using CounterStrikeSharp.API.Modules.Memory.DynamicFunctions;
using CounterStrikeSharp.API.Modules.Timers;
using CounterStrikeSharp.API.Modules.Utils;

namespace MoneyDrop;

public sealed class MoneyDropConfig : BasePluginConfig
{
    public bool EnablePickupSound { get; set; } = false;
}

public class MoneyDropPlugin : BasePlugin, IPluginConfig<MoneyDropConfig>
{
    public override string ModuleName => "Money Drop";
    public override string ModuleVersion => "1.0.0";
    public override string ModuleAuthor => "Wurind";
    public override string ModuleDescription =>
        "Animated collectible money drops for CS2.";

    private const string MoneyModel =
        "models/gameplay/cash_stack/cash_stack.vmdl";

    private const string PickupSound =
        "sounds/moneypickup.vsnd_c";

    private const string WeaponDropLinuxSignature =
        "55 48 89 E5 41 54 49 89 F4 53 E8 ? ? ? ? 48 85 C0 74 ? 48 89 C3";

    private const int MaxMoney = 16000;
    private const int DeathMoneyDivide = 2;
    private const int ManualDropAmount = 1000;

    private const float PickupHorizontalDistance = 28.0f;
    private const float PickupVerticalDistance = 72.0f;

    private const float ManualForwardSpeed = 380.0f;
    private const float ManualUpSpeed = 90.0f;

    private const float DeathHorizontalSpeed = 80.0f;
    private const float DeathUpSpeed = 95.0f;

    private const double PickupEnableDelayMs = 180.0;

    private readonly List<DroppedMoney> _drops = new();

    private readonly Dictionary<ulong, DateTime>
        _manualDropCooldown = new();

    private DateTime _nextPickupCheck =
        DateTime.MinValue;

    public MoneyDropConfig Config { get; set; } = new();

    public void OnConfigParsed(MoneyDropConfig config) => Config = config;

    private MemoryFunctionVoid<CCSPlayerController, nint, nint>? _weaponDropFunction;
    private int _generation;


    public override void Load(bool hotReload)
    {
        RegisterEventHandler<EventPlayerDeath>(
            OnPlayerDeath,
            HookMode.Pre
        );

        RegisterEventHandler<EventRoundStart>(
            OnRoundStart,
            HookMode.Post
        );

        RegisterListener<Listeners.OnServerPrecacheResources>(
            manifest =>
            {
                manifest.AddResource(MoneyModel);
                if (Config.EnablePickupSound)
                {
                    try { manifest.AddResource(PickupSound); }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[MoneyDrop] Sound precache failed: {ex.Message}");
                        Config.EnablePickupSound = false;
                    }
                }
            }
        );

        RegisterListener<Listeners.OnMapStart>(
            _ =>
            {
                RemoveAllDrops();
                _manualDropCooldown.Clear();
                _nextPickupCheck = DateTime.MinValue;
            }
        );

        RegisterListener<Listeners.OnTick>(
            OnTick
        );

        if (OperatingSystem.IsLinux())
        {
            try
            {
                _weaponDropFunction = new(WeaponDropLinuxSignature, Addresses.ServerPath);
                _weaponDropFunction.Hook(OnWeaponDrop, HookMode.Pre);
            }
            catch (Exception ex)
            {
                _weaponDropFunction = null;
                Console.WriteLine($"[MoneyDrop] Manual drops unavailable: {ex.Message}");
            }
        }
        else
        {
            Console.WriteLine("[MoneyDrop] Manual drops are only supported on Linux.");
        }

        Console.WriteLine(
            "[MoneyDrop] v1.0.0 loaded."
        );
    }

    public override void Unload(bool hotReload)
    {
        try
        {
            _weaponDropFunction?.Unhook(
                OnWeaponDrop,
                HookMode.Pre
            );
        }
        catch
        {
        }

        RemoveAllDrops();
        _manualDropCooldown.Clear();
    }

    private HookResult OnWeaponDrop(
        DynamicHook hook)
    {
        CCSPlayerController? player;

        try
        {
            player =
                hook.GetParam<CCSPlayerController>(0);
        }
        catch
        {
            return HookResult.Continue;
        }

        if (player == null ||
            !player.IsValid ||
            player.IsBot ||
            player.IsHLTV)
        {
            return HookResult.Continue;
        }

        var pawn =
            player.PlayerPawn.Value;

        if (pawn == null ||
            !pawn.IsValid ||
            pawn.LifeState !=
            (byte)LifeState_t.LIFE_ALIVE)
        {
            return HookResult.Continue;
        }

        var weapon =
            pawn.WeaponServices?
                .ActiveWeapon.Value;

        if (weapon == null ||
            !weapon.IsValid)
        {
            return HookResult.Continue;
        }

        if (!IsKnife(weapon))
            return HookResult.Continue;

        var moneyServices =
            player.InGameMoneyServices;

        if (moneyServices == null)
            return HookResult.Handled;

        int currentMoney =
            moneyServices.Account;

        if (currentMoney <= 0)
            return HookResult.Handled;

        ulong steamId =
            player.SteamID;

        if (_manualDropCooldown.TryGetValue(
                steamId,
                out DateTime lastDrop) &&
            (DateTime.UtcNow - lastDrop)
                .TotalMilliseconds < 250.0)
        {
            return HookResult.Handled;
        }

        _manualDropCooldown[steamId] =
            DateTime.UtcNow;

        int amount =
            Math.Min(
                ManualDropAmount,
                currentMoney
            );

        var origin =
            pawn.AbsOrigin;

        if (origin == null)
            return HookResult.Handled;

        var position =
            new Vector(
                origin.X,
                origin.Y,
                origin.Z
            );

        var eyeAngles =
            new QAngle(
                pawn.EyeAngles.X,
                pawn.EyeAngles.Y,
                pawn.EyeAngles.Z
            );

        int generation = _generation;
        Server.NextFrame(() =>
        {
            if (generation != _generation || !player.IsValid || player.SteamID != steamId)
                return;

            SpawnManualMoney(position, eyeAngles, amount, player, steamId, generation);
        });

        return HookResult.Handled;
    }

    private HookResult OnPlayerDeath(
        EventPlayerDeath @event,
        GameEventInfo info)
    {
        var victim =
            @event.Userid;

        if (victim == null ||
            !victim.IsValid)
        {
            return HookResult.Continue;
        }

        var pawn =
            victim.PlayerPawn.Value;

        if (pawn == null ||
            !pawn.IsValid)
        {
            return HookResult.Continue;
        }

        var origin =
            pawn.AbsOrigin;

        if (origin == null)
            return HookResult.Continue;

        var moneyServices =
            victim.InGameMoneyServices;

        if (moneyServices == null)
            return HookResult.Continue;

        int currentMoney =
            moneyServices.Account;

        if (currentMoney <= 0)
            return HookResult.Continue;

        int amountToDrop =
            currentMoney /
            DeathMoneyDivide;

        if (amountToDrop <= 0)
            return HookResult.Continue;

        var position =
            new Vector(
                origin.X,
                origin.Y,
                origin.Z
            );

        int generation = _generation;
        ulong steamId = victim.SteamID;
        Server.NextFrame(() =>
        {
            if (generation != _generation || !victim.IsValid || victim.SteamID != steamId)
                return;

            SpawnSplitMoney(position, amountToDrop, victim, steamId, generation);
        });

        return HookResult.Continue;
    }

    private void SpawnManualMoney(
        Vector position,
        QAngle angles,
        int amount, CCSPlayerController owner, ulong steamId, int generation)
    {
        var forward =
            GetForwardVector(
                angles
            );

        float length =
            MathF.Sqrt(
                forward.X * forward.X +
                forward.Y * forward.Y
            );

        float forwardX =
            forward.X;

        float forwardY =
            forward.Y;

        if (length > 0.001f)
        {
            forwardX /= length;
            forwardY /= length;
        }

        var spawnPosition =
            new Vector(
                position.X +
                forwardX * 38.0f,

                position.Y +
                forwardY * 38.0f,

                position.Z + 38.0f
            );

        var velocity =
            new Vector(
                forwardX *
                ManualForwardSpeed,

                forwardY *
                ManualForwardSpeed,

                ManualUpSpeed
            );

        SpawnMoney(
            spawnPosition,
            velocity,
            amount, owner, steamId, generation, true
        );
    }

    private void SpawnSplitMoney(
        Vector position,
        int totalAmount, CCSPlayerController owner, ulong steamId, int generation)
    {
        int remaining =
            totalAmount;

        while (remaining > 0)
        {
            int pileAmount =
                Math.Min(
                    1000,
                    remaining
                );

            remaining -=
                pileAmount;

            float velocityX =
                Random.Shared.NextSingle() *
                DeathHorizontalSpeed *
                2.0f -
                DeathHorizontalSpeed;

            float velocityY =
                Random.Shared.NextSingle() *
                DeathHorizontalSpeed *
                2.0f -
                DeathHorizontalSpeed;

            float velocityZ =
                DeathUpSpeed +
                Random.Shared.NextSingle() *
                35.0f;

            var spawnPosition =
                new Vector(
                    position.X,
                    position.Y,
                    position.Z + 26.0f
                );

            var velocity =
                new Vector(
                    velocityX,
                    velocityY,
                    velocityZ
                );

            SpawnMoney(
                spawnPosition,
                velocity,
                pileAmount, owner, steamId, generation, false
            );
        }
    }

    private void SpawnMoney(
        Vector position,
        Vector velocity,
        int amount, CCSPlayerController owner, ulong steamId, int generation, bool manual)
    {
        CPhysicsPropOverride? entity =
            null;

        try
        {
            entity =
                Utilities.CreateEntityByName
                    <CPhysicsPropOverride>(
                        "prop_physics_override"
                    );

            if (entity == null ||
                !entity.IsValid)
            {
                Console.WriteLine(
                    "[MoneyDrop] Failed to create money entity."
                );

                return;
            }

            entity.SetModel(
                MoneyModel
            );

            entity.DispatchSpawn();

            if (!entity.IsValid)
            {
                Console.WriteLine(
                    "[MoneyDrop] Money entity invalid after spawn."
                );

                return;
            }

            var drop =
                new DroppedMoney
                {
                    Entity =
                        entity,

                    Amount =
                        amount,

                    PickupEnabledAt =
                        DateTime.MaxValue
                };

            _drops.Add(
                drop
            );

            Server.NextFrame(
                () =>
                {
                    try
                    {
                        if (generation != _generation || !_drops.Contains(drop) ||
                            drop.Entity == null || !drop.Entity.IsValid ||
                            !owner.IsValid || owner.SteamID != steamId)
                        {
                            if (_drops.Contains(drop)) RemoveDrop(drop);
                            return;
                        }

                        var account = owner.InGameMoneyServices;
                        int charge = Math.Min(amount, account?.Account ?? 0);
                        if (account == null || charge <= 0)
                        {
                            RemoveDrop(drop);
                            return;
                        }

                        var angle =
                            new QAngle(
                                0.0f,

                                Random.Shared.NextSingle() *
                                360.0f,

                                0.0f
                            );

                        /*
                         * This single visible cash-stack entity now
                         * handles both the visuals and all VPhysics.
                         *
                         * No second model exists anymore.
                         */
                        drop.Entity.Teleport(
                            position,
                            angle,
                            velocity
                        );

                        // Charge only after the entity has been created and positioned.
                        account.Account -= charge;
                        drop.Amount = charge;
                        drop.PickupEnabledAt = DateTime.UtcNow.AddMilliseconds(PickupEnableDelayMs);
                        try
                        {
                            Utilities.SetStateChanged(owner, "CCSPlayerController", "m_pInGameMoneyServices");
                            if (manual) ScreenFade(owner, 255, 30, 30, 75);
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"[MoneyDrop] Balance notification failed: {ex.Message}");
                        }
                    }
                    catch (Exception ex)
                    {
                        RemoveDrop(drop);
                        Console.WriteLine($"[MoneyDrop] Positioning error: {ex.Message}");
                    }
                }
            );
        }
        catch (Exception ex)
        {
            Console.WriteLine(
                $"[MoneyDrop] Spawn error: {ex}"
            );

            try
            {
                if (entity != null &&
                    entity.IsValid)
                {
                    entity.Remove();
                }
            }
            catch
            {
            }
        }
    }

    private void OnTick()
    {
        DateTime now =
            DateTime.UtcNow;

        if (now <
            _nextPickupCheck)
        {
            return;
        }

        _nextPickupCheck =
            now.AddMilliseconds(
                40.0
            );

        CheckMoneyPickups(
            now
        );
    }

    private void CheckMoneyPickups(
        DateTime now)
    {
        if (_drops.Count == 0)
            return;

        foreach (
            var drop in
            _drops.ToArray())
        {
            if (now <
                drop.PickupEnabledAt)
            {
                continue;
            }

            if (drop.Entity == null ||
                !drop.Entity.IsValid)
            {
                RemoveDrop(
                    drop
                );

                continue;
            }

            var dropPosition =
                drop.Entity.AbsOrigin;

            if (dropPosition == null)
                continue;

            foreach (
                var player in
                Utilities.GetPlayers())
            {
                if (!player.IsValid ||
                    player.IsBot ||
                    player.IsHLTV)
                {
                    continue;
                }

                var pawn =
                    player.PlayerPawn.Value;

                if (pawn == null ||
                    !pawn.IsValid ||
                    pawn.LifeState !=
                    (byte)LifeState_t.LIFE_ALIVE)
                {
                    continue;
                }

                var playerPosition =
                    pawn.AbsOrigin;

                if (playerPosition == null)
                    continue;

                float dx =
                    playerPosition.X -
                    dropPosition.X;

                float dy =
                    playerPosition.Y -
                    dropPosition.Y;

                float dz =
                    MathF.Abs(
                        playerPosition.Z -
                        dropPosition.Z
                    );

                float horizontalDistanceSquared =
                    dx * dx +
                    dy * dy;

                if (horizontalDistanceSquared >
                    PickupHorizontalDistance *
                    PickupHorizontalDistance)
                {
                    continue;
                }

                if (dz >
                    PickupVerticalDistance)
                {
                    continue;
                }

                var moneyServices =
                    player.InGameMoneyServices;

                if (moneyServices == null)
                    continue;

                int currentMoney =
                    moneyServices.Account;

                if (currentMoney >=
                    MaxMoney)
                {
                    continue;
                }

                int availableSpace =
                    MaxMoney -
                    currentMoney;

                int amountToGive =
                    Math.Min(
                        drop.Amount,
                        availableSpace
                    );

                if (amountToGive <= 0)
                    continue;

                moneyServices.Account =
                    currentMoney +
                    amountToGive;

                if (amountToGive >=
                    drop.Amount)
                {
                    RemoveDrop(
                        drop
                    );
                }
                else
                {
                    drop.Amount -=
                        amountToGive;
                }

                try
                {
                    Utilities.SetStateChanged(player, "CCSPlayerController", "m_pInGameMoneyServices");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[MoneyDrop] Balance notification failed: {ex.Message}");
                }
                PlayPickupSound(player);
                ScreenFade(player, 30, 255, 30, 75);
                break;
            }
        }
    }

    private void PlayPickupSound(
        CCSPlayerController player)
    {
        if (!Config.EnablePickupSound)
            return;

        try
        {
            if (!player.IsValid)
                return;

            player.ExecuteClientCommand(
                $"play \"{PickupSound}\""
            );
        }
        catch
        {
        }
    }

    private static bool IsKnife(
        CBasePlayerWeapon weapon)
    {
        return weapon.DesignerName.Contains(
            "knife",
            StringComparison.OrdinalIgnoreCase
        );
    }

    private void ScreenFade(
        CCSPlayerController player,
        int red,
        int green,
        int blue,
        int alpha)
    {
        try
        {
            var pawn =
                player.PlayerPawn.Value;

            if (pawn == null ||
                !pawn.IsValid)
            {
                return;
            }

            var fade =
                Utilities.CreateEntityByName
                    <CEnvFade>(
                        "env_fade"
                    );

            if (fade == null ||
                !fade.IsValid)
            {
                return;
            }

            fade.Duration =
                0.10f;

            fade.HoldDuration =
                0.03f;

            fade.FadeColor =
                Color.FromArgb(
                    alpha,
                    red,
                    green,
                    blue
                );

            fade.Spawnflags =
                4u;

            fade.DispatchSpawn();

            if (!fade.IsValid)
                return;

            fade.AcceptInput(
                "Fade",
                pawn,
                pawn
            );

            AddTimer(
                0.5f,
                () =>
                {
                    try
                    {
                        if (fade.IsValid)
                            fade.Remove();
                    }
                    catch
                    {
                    }
                },
                TimerFlags.STOP_ON_MAPCHANGE
            );
        }
        catch
        {
        }
    }

    private HookResult OnRoundStart(
        EventRoundStart @event,
        GameEventInfo info)
    {
        RemoveAllDrops();

        return HookResult.Continue;
    }

    private void RemoveDrop(
        DroppedMoney drop)
    {
        _drops.Remove(
            drop
        );

        try
        {
            if (drop.Entity != null &&
                drop.Entity.IsValid)
            {
                drop.Entity.Remove();
            }
        }
        catch
        {
        }
    }

    private void RemoveAllDrops()
    {
        _generation++;
        foreach (
            var drop in
            _drops.ToArray())
        {
            try
            {
                if (drop.Entity != null &&
                    drop.Entity.IsValid)
                {
                    drop.Entity.Remove();
                }
            }
            catch
            {
            }
        }

        _drops.Clear();
    }

    private static Vector GetForwardVector(
        QAngle angles)
    {
        float pitch =
            angles.X *
            (
                MathF.PI /
                180.0f
            );

        float yaw =
            angles.Y *
            (
                MathF.PI /
                180.0f
            );

        float cosPitch =
            MathF.Cos(
                pitch
            );

        return new Vector(
            cosPitch *
            MathF.Cos(
                yaw
            ),

            cosPitch *
            MathF.Sin(
                yaw
            ),

            -MathF.Sin(
                pitch
            )
        );
    }

    private sealed class DroppedMoney
    {
        public CPhysicsPropOverride? Entity
        {
            get;
            init;
        }

        public int Amount
        {
            get;
            set;
        }

        public DateTime PickupEnabledAt
        {
            get;
            set;
        }
    }
}

using GameNetcodeStuff;
using JetBrains.Annotations;
using Unity.Netcode;
using UnityEngine;

namespace MissileTurret;

public class MissileTurretAI : NetworkBehaviour, IIndoorMapHazard
{
    public Transform rod;
    public Transform rail;
    public GameObject missile;
    public GameObject laser;

    public static float RotationRange;
    public static float RotationSpeed;
    private float _currentRotationSpeed;

    private enum MissileTurretState
    {
        SEARCHING,
        FIRING,
        CHARGING,
        DISABLED
    }

    private MissileTurretState _state;
    private MissileTurretState _lastState;

    [CanBeNull] private PlayerControllerB _targetPlayer;
    private RaycastHit _hit;

    private float _currentReloadTime;
    public static float ReloadTimeSeconds;

    private float _currentChargeTime;
    public static float ChargeTimeSeconds;

    public AudioSource acquireTargetAudio;
    public AudioSource disableAudio;
    public AudioSource enableAudio;

    private float _currentDisableTime = 0.0f;
    public static float DisableTimeSeconds = 8.0f;

    public bool IsActivated()
    {
        return _state is not MissileTurretState.DISABLED && _currentReloadTime <= 0.0f;
    }

    public bool IsExtremelyHazardous()
    {
        return _state is MissileTurretState.CHARGING or MissileTurretState.FIRING;
    }

    public IndoorMapHazardType GetMapHazardType()
    {
        return Plugin.MissileTurretMapType;
    }

    private void Awake()
    {
        _currentReloadTime = ReloadTimeSeconds;
        _currentChargeTime = ChargeTimeSeconds;
        _currentRotationSpeed = RotationSpeed;
        _currentDisableTime = DisableTimeSeconds;

        if (TryGetComponent(out TerminalAccessibleObject tao))
        {
            tao.terminalCodeEvent.AddListener(DisableTurret);
        }

        laser.SetActive(false);
    }

    private void Update()
    {
        MissileTurretState stateToChangeTo = _state;

        // if (_targetPlayer is null && _state != MissileTurretState.DISABLED)
        // {
        //     stateToChangeTo = MissileTurretState.SEARCHING;
        //     laser.SetActive(false);
        //     ToggleLaserClientRpc(false);
        //     MissileTurret.TheLogger.LogInfo("The laser was toggled OFF IN THE BENINGING");
        // }
        switch (_state)
        {
            case MissileTurretState.SEARCHING:

                if (Physics.Raycast(rod.position + rod.up, rod.up, out _hit, 30.0f, 1051400,
                        QueryTriggerInteraction.Ignore) && _hit.collider != null)
                {
                    // This check prevents it from entering the CHARGING state if _targetPlayer is null, preventing the CHARGING -> SEARCHING loop
                    if (_targetPlayer != null || _hit.collider.TryGetComponent(out _targetPlayer))
                    {
                        stateToChangeTo = MissileTurretState.CHARGING;
                    }
                }
                else
                {
                    _targetPlayer = null;
                    stateToChangeTo = MissileTurretState.SEARCHING;
                }

                float yaw = rod.localEulerAngles.z;

                if ((yaw > RotationRange && yaw <= 180.0f && _currentRotationSpeed > 0.0f) ||
                    (yaw < 360.0f - RotationRange && yaw > 180.0f && _currentRotationSpeed < 0.0f))
                {
                    if (IsServer)
                        SetSpeedClientRpc(-_currentRotationSpeed);

                    break;
                }

                rod.Rotate(Vector3.forward, _currentRotationSpeed * Time.deltaTime);

                break;

            case MissileTurretState.CHARGING:

                if (_lastState != MissileTurretState.CHARGING)
                {
                    acquireTargetAudio.Play();
                    if (IsServer)
                        ToggleLaserClientRpc(true);

                }

                if (_currentChargeTime <= 0 && _targetPlayer != null)
                {
                    _currentChargeTime = ChargeTimeSeconds;
                    if ((!Physics.Raycast(rod.position + rod.up, _targetPlayer.transform.position - rod.position,
                        out _hit, 30.0f, 1051400, QueryTriggerInteraction.Ignore)
                            || _hit.collider == null || !_hit.collider.TryGetComponent(out _targetPlayer)))
                    {
                        stateToChangeTo = MissileTurretState.SEARCHING;
                    }
                    else stateToChangeTo = MissileTurretState.FIRING;

                    if (IsServer)
                        ToggleLaserClientRpc(false);

                }
                else
                    _currentChargeTime -= Time.deltaTime;

                break;

            case MissileTurretState.FIRING:

                if (_targetPlayer == null)
                {
                    stateToChangeTo = MissileTurretState.SEARCHING;
                    break;
                }

                if (_lastState != MissileTurretState.FIRING)
                {
                    if (IsServer)
                    {
                        MissileAI ai = Instantiate(Plugin.MissilePrefab, rod.position + (Vector3.up), Quaternion.LookRotation(rod.up) * Quaternion.Euler(2f, 0f, 0f)).GetComponent<MissileAI>();
                        ai.player = _targetPlayer.transform;
                        ai.GetComponent<NetworkObject>().Spawn(true);
                        // fo sho fo real

                        ToggleMissileClientRpc(false);
                    }

                }

                if (_currentReloadTime <= 0.0f)
                {
                    if (IsServer)
                        ToggleMissileClientRpc(true);

                    _currentReloadTime = ReloadTimeSeconds;
                    stateToChangeTo = MissileTurretState.SEARCHING;
                }
                else
                    _currentReloadTime -= Time.deltaTime;

                break;

            case MissileTurretState.DISABLED:

                if (_lastState != MissileTurretState.DISABLED)
                {
                    disableAudio.Play();

                    if (IsServer)
                    {
                        Vector3 angles = rail.localEulerAngles;
                        angles.x = -30.0f;
                        rail.localEulerAngles = angles;

                        Vector3 pos = rail.localPosition;
                        pos.y = -0.67f;
                        rail.localPosition = pos;

                        SetRailClientRpc(angles, pos);
                    }

                }

                if (_currentDisableTime <= 0)
                {
                    _currentDisableTime = DisableTimeSeconds;
                    enableAudio.Play();

                    if (IsServer)
                    {
                        Vector3 angles = rail.localEulerAngles;
                        angles.x = 0.0f;
                        rail.localEulerAngles = angles;

                        Vector3 pos = rail.localPosition;
                        pos.y = 0.0f;
                        rail.localPosition = pos;

                        SetRailClientRpc(angles, pos);
                    }

                    stateToChangeTo = MissileTurretState.SEARCHING;
                }
                else
                    _currentDisableTime -= Time.deltaTime;

                break;
            default:
                break;
        }

        _lastState = _state;

        if (stateToChangeTo != _state && IsServer)
        {
            _state = stateToChangeTo;
            SetStateClientRpc(_state, _lastState);
        }
    }

    public void DisableTurret(PlayerControllerB pc)
    {
        if (pc != null && pc.IsOwner)
            SetStateClientRpc(MissileTurretState.DISABLED, _state);
    }

    [ClientRpc(RequireOwnership = false)] // Allow clients to switch state (and allow deactivating).
    private void SetStateClientRpc(MissileTurretState state, MissileTurretState lastState)
    {
        _state = state;
        _lastState = lastState;
    }

    [ClientRpc(DeferLocal = true)] // Waiting for a frame on the host to simulate client latency.
    private void SetSpeedClientRpc(float rotationSpeed)
    {
        _currentRotationSpeed = rotationSpeed;
    }

    [ClientRpc]
    private void SetRailClientRpc(Vector3 localEulers, Vector3 localPos)
    {
        rail.localPosition = localPos;
        rail.localEulerAngles = localEulers;
    }

    [ClientRpc]
    private void ToggleMissileClientRpc(bool active)
    {
        missile.SetActive(active);
    }

    [ClientRpc]
    private void ToggleLaserClientRpc(bool active) // this might not be necessary at all
    {
        laser.SetActive(active); // it was necessary, I checked
    }
}

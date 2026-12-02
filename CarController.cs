using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// GTA IV Style Vehicle Physics Controller for Unity.
/// Delivers the authentic Euphoria/RAGE vehicle experience:
/// - Heavy inertia and momentum feel
/// - Tucked, realistic suspension stance with natural damping & bump stops
/// - Signature 2nd-order harmonic chassis body roll (body sway) and pitch (brake dive / acceleration squat)
/// - Perfectly aligned wheels (axle-locked, wobble-free rotation, 100% distance-accurate rolling)
/// - Mechanical bump stops preventing tire clipping through fenders under high-G turns
/// - Progressive dynamic weight transfer (braking unloads rear -> easy oversteer/drifting)
/// - Multi-gear automatic transmission with shift torque dips and RPM simulation
/// - Handbrake drift dynamics (rear wheel lock + progressive lateral grip drop)
/// - Dynamic ground skidmarks on asphalt & white tire smoke plumes
/// - Speed-sensitive steering with smooth turn rate
/// - Low-speed burnout mode (holding Throttle + Brake/Handbrake)
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class CarController : MonoBehaviour
{
    public enum DriveType
    {
        AllWheelDrive,
        RearWheelDrive,
        FrontWheelDrive
    }

    [System.Serializable]
    public class WheelVisualData
    {
        public WheelCollider collider;
        public Transform visualTransform;
        public bool isFront;

        [HideInInspector] public Vector3 initialLocalPos;
        [HideInInspector] public Quaternion initialLocalRot;
        [HideInInspector] public float spinAngle;
        [HideInInspector] public int lastSkidmarkIndex = -1;
        [HideInInspector] public ParticleSystem smokeParticles;
    }

    // =========================================================================
    // INSPECTOR SETTINGS
    // =========================================================================

    [Header("--- Drivetrain & Engine ---")]
    [Tooltip("Drivetrain layout: AWD (4x4), RWD (sports/muscle), or FWD")]
    public DriveType driveType = DriveType.AllWheelDrive;

    [Range(0f, 1f)]
    [Tooltip("Torque distribution between front and rear axles (0 = 100% rear, 0.4 = 40% front / 60% rear, 1 = 100% front)")]
    public float frontDriveBias = 0.4f;

    [Tooltip("Base motor torque in Nm")]
    public float motorForce = 5800f;

    [Tooltip("Maximum forward speed in km/h")]
    public float maxSpeed = 180f;

    [Tooltip("Maximum reverse speed in km/h")]
    public float maxReverseSpeed = 45f;

    [Tooltip("Set to true if the 3D model was exported facing -Z (backwards)")]
    public bool isModelReversed = true;

    [Header("--- Stance & Wheel Tuck ---")]
    [Range(-0.012f, 0.012f)]
    [Tooltip("Adjusts vehicle body height relative to wheels (negative = lower body closer to wheels)")]
    public float chassisStanceOffset = -0.0030f;

    [Range(-0.01f, 0.01f)]
    [Tooltip("Vertical tuck offset for wheel visuals (positive = tucks wheels higher into fender arches)")]
    public float visualWheelTuckOffset = 0.0008f;

    [Tooltip("Multiplier for wheel rolling rotation (1.0 = exact 1:1 ground distance travel)")]
    public float wheelRotationMultiplier = 1.0f;

    [Header("--- Suspension Limits & Mechanical Bump Stops ---")]
    [Range(0.0005f, 0.006f)]
    [Tooltip("Maximum upward compression travel for front wheels before hitting mechanical bump stop (prevents clipping through front fenders)")]
    public float maxFrontWheelCompression = 0.0018f;

    [Range(0.0005f, 0.008f)]
    [Tooltip("Maximum upward compression travel for rear wheels before hitting bump stop")]
    public float maxRearWheelCompression = 0.0028f;

    [Range(0.001f, 0.010f)]
    [Tooltip("Maximum downward droop travel for wheels")]
    public float maxWheelDroop = 0.0055f;

    [Tooltip("Dynamic clearance reduction per degree of chassis roll (lowers bump stop on rolled side to keep tire clear of tilted fender)")]
    public float rollBumpStopAdjustment = 0.00018f;

    [Header("--- Transmission & Engine RPM ---")]
    [Tooltip("Number of forward gears in the automatic transmission")]
    public int numberOfGears = 5;

    [Tooltip("Gear ratios from 1st to top gear")]
    public float[] gearRatios = new float[] { 5.0f, 2.85f, 1.85f, 1.35f, 1.10f };

    [Tooltip("Reverse gear ratio")]
    public float reverseGearRatio = 3.6f;

    [Tooltip("Final drive differential ratio")]
    public float finalDriveRatio = 3.6f;

    [Tooltip("Idle engine RPM")]
    public float idleRPM = 850f;

    [Tooltip("Redline maximum RPM")]
    public float maxRPM = 6500f;

    [Tooltip("RPM threshold to trigger upshift")]
    public float shiftUpRPM = 5200f;

    [Tooltip("RPM threshold to trigger downshift")]
    public float shiftDownRPM = 2400f;

    [Tooltip("Gear shift duration in seconds (torque dip)")]
    public float shiftDuration = 0.16f;

    [Header("--- Steering Dynamics ---")]
    [Tooltip("Maximum steer angle at low speeds (degrees)")]
    public float maxSteerAngle = 36f;

    [Tooltip("Steer angle limit at high speed to prevent twitchy rollovers")]
    public float highSpeedSteerAngle = 10f;

    [Tooltip("Speed in km/h at which high-speed steer angle is reached")]
    public float steerReductionSpeed = 140f;

    [Tooltip("Steering turn rate speed (degrees per second)")]
    public float steerSpeed = 140f;

    [Header("--- Brakes, Handbrake & Burnout ---")]
    [Tooltip("Main service brake torque (Nm)")]
    public float brakeForce = 12000f;

    [Range(0f, 1f)]
    [Tooltip("Front-to-rear brake distribution balance (0.65 = 65% front, 35% rear)")]
    public float brakeBias = 0.65f;

    [Tooltip("Handbrake torque applied to rear wheels (Nm)")]
    public float handbrakeForce = 22000f;

    [Range(0.1f, 1f)]
    [Tooltip("Rear sideways friction multiplier when handbraking (lower = slippery tail)")]
    public float handbrakeRearStiffness = 0.48f;

    [Tooltip("Rate at which tire grip recovers after releasing handbrake")]
    public float gripRecoveryRate = 3.0f;

    [Header("--- GTA IV Chassis Body Dynamics ---")]
    [Tooltip("Transform of the car body (UVset4_PlastiqueTemoin_low). Auto-found if null.")]
    public Transform chassisBody;

    [Tooltip("Outward body roll per G of lateral acceleration (degrees/G)")]
    public float rollSensitivity = 8.0f;

    [Tooltip("Maximum body roll clamp (degrees)")]
    public float maxRollAngle = 7.0f;

    [Tooltip("Pitch dive/squat per G of longitudinal acceleration (degrees/G)")]
    public float pitchSensitivity = 5.5f;

    [Tooltip("Maximum body pitch clamp (degrees)")]
    public float maxPitchAngle = 7.0f;

    [Tooltip("Natural resonant oscillation frequency of chassis sway (Hz). GTA IV feels best around 1.1 - 1.3 Hz.")]
    public float bodyOscillationFrequency = 1.15f;

    [Range(0.1f, 1f)]
    [Tooltip("Chassis damping ratio (0.38 - 0.45 = authentic smooth GTA IV bounce without jarring)")]
    public float bodyDampingRatio = 0.42f;

    [Tooltip("Chassis vertical bounce sensitivity from suspension movement")]
    public float bounceSensitivity = 0.12f;

    [Header("--- Physics & Weight Transfer ---")]
    [Tooltip("Center of mass reference transform. Auto-found or computed if null.")]
    public Transform centerOfMass;

    [Tooltip("Center of mass local offset if centerOfMass transform is null")]
    public Vector3 centerOfMassOffset = new Vector3(0f, 0.018f, -0.004f);

    [Tooltip("Soft anti-roll bar stiffness (Nm) allowing body articulation")]
    public float antiRollForce = 3800f;

    [Range(0f, 1f)]
    [Tooltip("Weight transfer modulation of tire lateral grip (loads front, frees rear)")]
    public float weightTransferGripFactor = 0.35f;

    [Tooltip("Aerodynamic downforce multiplier")]
    public float downforce = 45f;

    [Header("--- Wheel Colliders ---")]
    public WheelCollider frontLeftCollider;
    public WheelCollider frontRightCollider;
    public WheelCollider rearLeftCollider;
    public WheelCollider rearRightCollider;

    [Header("--- Wheel Prefabs / Visual Transforms ---")]
    public Transform frontLeftTransform;
    public Transform frontRightTransform;
    public Transform rearLeftTransform;
    public Transform rearRightTransform;

    [Header("--- Wheel Auto-Configuration ---")]
    [Tooltip("Automatically setup WheelCollider suspension travel, spring, damper and friction curves on Start")]
    public bool autoConfigureWheelColliders = true;

    [Tooltip("Suspension travel distance in local units (0.0055 = 5.5cm at scale 10, keeps wheels tucked in arches)")]
    public float suspensionDistance = 0.0055f;

    [Tooltip("Suspension spring stiffness (N/m)")]
    public float suspensionSpring = 45000f;

    [Tooltip("Suspension damper (Ns/m)")]
    public float suspensionDamper = 3800f;

    [Range(0f, 1f)]
    [Tooltip("Suspension target rest position (0.25 = wheels sit high and tucked inside fenders at rest)")]
    public float suspensionTargetPosition = 0.25f;

    [Tooltip("Base forward tire friction stiffness")]
    public float baseForwardStiffness = 1.05f;

    [Tooltip("Base sideways tire friction stiffness")]
    public float baseSidewaysStiffness = 0.98f;

    [Header("--- Skidmarks & Tire Smoke ---")]
    [Tooltip("Enable dynamic ground skidmarks when drifting, braking or burning out")]
    public bool enableSkidmarks = true;

    [Tooltip("Tire skid mark width in meters (auto-matches tire width)")]
    public float skidmarkWidth = 0.076f;

    [Tooltip("Lateral slip threshold above which tires leave skidmarks")]
    public float lateralSlipThreshold = 0.22f;

    [Tooltip("Longitudinal brake slip threshold above which tires leave skidmarks")]
    public float longitudinalSlipThreshold = 0.35f;

    [Tooltip("Enable white tire smoke plumes when skidding or burning out")]
    public bool enableTireSmoke = true;

    [Header("--- Telemetry & Debug ---")]
    [Tooltip("Show on-screen GTA IV HUD (Speed, RPM, Gear, G-Force, Roll/Pitch)")]
    public bool showDebugHUD = true;

    // =========================================================================
    // RUNTIME STATE
    // =========================================================================

    private Rigidbody rb;
    private AudioSource audioSource;
    private WheelVisualData[] wheels;

    // Inputs
    private float forwardInput;
    private float turnInput;
    private bool isHandbraking;

    // Speeds and Motion
    private float currentSpeedKmh;
    private float forwardSpeed;
    private float lateralSpeed;
    private Vector3 previousVelocity;
    private Vector3 currentAcceleration;

    // Steering
    private float currentSteerAngle;

    // Transmission & RPM
    private int currentGear = 1;
    private float engineRPM;
    private bool isShifting;
    private float shiftTimer;
    private bool isBurnout;

    // Dynamic Tire Grip
    private float currentRearGripMultiplier = 1f;

    // 2nd-Order Chassis Oscillation (Body Sway)
    private Vector3 initialBodyPosition;
    private Quaternion initialBodyRotation;
    private float currentRollAngle;
    private float rollVelocity;
    private float currentPitchAngle;
    private float pitchVelocity;
    private float currentBounceOffset;
    private float bounceVelocity;

    // Directions
    public Vector3 ForwardDir => isModelReversed ? -transform.forward : transform.forward;
    public Vector3 RightDir => isModelReversed ? -transform.right : transform.right;
    public Vector3 UpDir => transform.up;

    // Public Telemetry Getters
    public float SpeedKmh => currentSpeedKmh;
    public float ForwardSpeed => forwardSpeed;
    public float EngineRPM => engineRPM;
    public int CurrentGear => currentGear;
    public bool IsShifting => isShifting;
    public bool IsBurnout => isBurnout;
    public float CurrentRoll => currentRollAngle;
    public float CurrentPitch => currentPitchAngle;
    public float LateralG => Vector3.Dot(currentAcceleration, RightDir) / 9.81f;
    public float LongitudinalG => Vector3.Dot(currentAcceleration, ForwardDir) / 9.81f;

    // =========================================================================
    // INITIALIZATION
    // =========================================================================

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        audioSource = GetComponent<AudioSource>();

        // Enable smooth visual interpolation for high-refresh-rate displays
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        if (rb.angularDrag < 0.5f) rb.angularDrag = 0.8f;
        if (rb.drag < 0.02f) rb.drag = 0.04f;

        // Center of mass configuration
        SetupCenterOfMass();

        // Visual Chassis Body setup for GTA IV body roll & pitch
        SetupChassisBody();

        // Initialize wheel visual data and lock initial offsets
        InitializeWheels();

        // Auto-configure WheelColliders for GTA IV physics if enabled
        if (autoConfigureWheelColliders)
        {
            ConfigureAllWheelColliders();
        }

        // Initialize dynamic ground skidmarks and tire smoke plumes
        InitializeSkidmarksAndSmoke();

        engineRPM = idleRPM;
        previousVelocity = rb.velocity;
    }

    private void SetupCenterOfMass()
    {
        if (centerOfMass != null)
        {
            rb.centerOfMass = centerOfMass.localPosition;
        }
        else
        {
            Transform comTransform = transform.Find("CenterOfMass");
            if (comTransform != null)
            {
                centerOfMass = comTransform;
                rb.centerOfMass = comTransform.localPosition;
            }
            else
            {
                rb.centerOfMass = centerOfMassOffset;
            }
        }
    }

    private void SetupChassisBody()
    {
        if (chassisBody == null)
        {
            Transform found = transform.Find("UVset4_PlastiqueTemoin_low");
            if (found != null)
            {
                chassisBody = found;
            }
            else
            {
                for (int i = 0; i < transform.childCount; i++)
                {
                    Transform child = transform.GetChild(i);
                    if (child.name != "Wheels" && child.name != "CenterOfMass" && !child.name.Contains("Wheel"))
                    {
                        chassisBody = child;
                        break;
                    }
                }
            }
        }

        if (chassisBody != null)
        {
            initialBodyPosition = chassisBody.localPosition;
            initialBodyRotation = chassisBody.localRotation;
        }
    }

    private void InitializeWheels()
    {
        wheels = new WheelVisualData[]
        {
            new WheelVisualData { collider = frontLeftCollider, visualTransform = frontLeftTransform, isFront = true },
            new WheelVisualData { collider = frontRightCollider, visualTransform = frontRightTransform, isFront = true },
            new WheelVisualData { collider = rearLeftCollider, visualTransform = rearLeftTransform, isFront = false },
            new WheelVisualData { collider = rearRightCollider, visualTransform = rearRightTransform, isFront = false }
        };

        foreach (var w in wheels)
        {
            if (w.visualTransform != null)
            {
                // Cache initial local offsets to preserve axle alignment and mesh yaw corrections (-15°/-17°)
                w.initialLocalPos = w.visualTransform.localPosition;
                w.initialLocalRot = w.visualTransform.localRotation;
            }
        }
    }

    private void ConfigureAllWheelColliders()
    {
        ConfigureSingleWheelCollider(frontLeftCollider, true);
        ConfigureSingleWheelCollider(frontRightCollider, true);
        ConfigureSingleWheelCollider(rearLeftCollider, false);
        ConfigureSingleWheelCollider(rearRightCollider, false);
    }

    private void ConfigureSingleWheelCollider(WheelCollider wc, bool isFront)
    {
        if (wc == null) return;

        wc.suspensionDistance = suspensionDistance;

        JointSpring spring = wc.suspensionSpring;
        // Firmer front springs resist heavy engine weight & cornering dive to protect fenders
        spring.spring = isFront ? 52000f : suspensionSpring;
        spring.damper = isFront ? 4200f : suspensionDamper;
        spring.targetPosition = isFront ? 0.30f : suspensionTargetPosition;
        wc.suspensionSpring = spring;

        WheelFrictionCurve fc = wc.forwardFriction;
        fc.extremumSlip = 0.35f;
        fc.extremumValue = 1.15f;
        fc.asymptoteSlip = 0.8f;
        fc.asymptoteValue = 0.75f;
        fc.stiffness = baseForwardStiffness;
        wc.forwardFriction = fc;

        WheelFrictionCurve sc = wc.sidewaysFriction;
        sc.extremumSlip = 0.25f;
        sc.extremumValue = 1.10f;
        sc.asymptoteSlip = 0.60f;
        sc.asymptoteValue = 0.80f;
        sc.stiffness = baseSidewaysStiffness;
        wc.sidewaysFriction = sc;
    }

    // =========================================================================
    // UPDATE CYCLES
    // =========================================================================

    private void Update()
    {
        GetPlayerInput();
        UpdateTransmissionTimers();
        UpdateSteeringAngle();
        UpdateChassisBodyVisual();
        UpdateWheelVisuals();
        UpdateEngineSound();
        UpdateSkidmarksAndSmoke();

        // Keyboard shortcuts
        if (Input.GetKeyDown(KeyCode.H)) showDebugHUD = !showDebugHUD;
        if (Input.GetKeyDown(KeyCode.R) && Vector3.Dot(transform.up, Vector3.up) < 0.2f) ResetOrientation();
    }

    private void FixedUpdate()
    {
        CalculateVehicleVelocities();
        CalculateAccelerationAndGForces();
        UpdateEngineRPM();
        UpdateAutomaticGearbox();
        HandleDrivetrainTorque();
        HandleBrakingAndHandbrake();
        ApplyDynamicWeightTransferGrip();
        ApplyAntiRollBars();
        ApplyDownforce();
        SolveChassisOscillator(Time.fixedDeltaTime);
    }

    // =========================================================================
    // INPUT HANDLING
    // =========================================================================

    private void GetPlayerInput()
    {
        forwardInput = 0f;
        turnInput = 0f;

        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) forwardInput += 1f;
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) forwardInput -= 1f;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) turnInput -= 1f;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) turnInput += 1f;

        float axisVert = Input.GetAxisRaw("Vertical");
        float axisHoriz = Input.GetAxisRaw("Horizontal");
        if (Mathf.Abs(axisVert) > Mathf.Abs(forwardInput)) forwardInput = axisVert;
        if (Mathf.Abs(axisHoriz) > Mathf.Abs(turnInput)) turnInput = axisHoriz;

        isHandbraking = Input.GetKey(KeyCode.Space);

        bool holdingBrake = (forwardInput < -0.1f && forwardSpeed > -1f) || isHandbraking;
        isBurnout = (Mathf.Abs(currentSpeedKmh) < 6f && forwardInput > 0.6f && holdingBrake);
    }

    // =========================================================================
    // VELOCITIES & G-FORCES
    // =========================================================================

    private void CalculateVehicleVelocities()
    {
        currentSpeedKmh = rb.velocity.magnitude * 3.6f;
        forwardSpeed = Vector3.Dot(rb.velocity, ForwardDir);
        lateralSpeed = Vector3.Dot(rb.velocity, RightDir);
    }

    private void CalculateAccelerationAndGForces()
    {
        currentAcceleration = (rb.velocity - previousVelocity) / Time.fixedDeltaTime;
        previousVelocity = rb.velocity;
    }

    // =========================================================================
    // STEERING DYNAMICS (SMOOTH, JITTER-FREE)
    // =========================================================================

    private void UpdateSteeringAngle()
    {
        float speedFactor = Mathf.Clamp01(currentSpeedKmh / steerReductionSpeed);
        float dynamicMaxSteer = Mathf.Lerp(maxSteerAngle, highSpeedSteerAngle, speedFactor);

        float targetSteer = dynamicMaxSteer * turnInput;
        currentSteerAngle = Mathf.MoveTowards(currentSteerAngle, targetSteer, steerSpeed * Time.deltaTime);

        if (frontLeftCollider != null) frontLeftCollider.steerAngle = currentSteerAngle;
        if (frontRightCollider != null) frontRightCollider.steerAngle = currentSteerAngle;
    }

    // =========================================================================
    // TRANSMISSION & ENGINE RPM
    // =========================================================================

    private void UpdateTransmissionTimers()
    {
        if (isShifting)
        {
            shiftTimer -= Time.deltaTime;
            if (shiftTimer <= 0f) isShifting = false;
        }
    }

    private void UpdateEngineRPM()
    {
        if (isBurnout)
        {
            engineRPM = Mathf.MoveTowards(engineRPM, maxRPM - Random.Range(0f, 300f), 8000f * Time.fixedDeltaTime);
            return;
        }

        float wheelRPM = 0f;
        int wheelCount = 0;
        if (driveType == DriveType.RearWheelDrive || driveType == DriveType.AllWheelDrive)
        {
            if (rearLeftCollider != null) { wheelRPM += Mathf.Abs(rearLeftCollider.rpm); wheelCount++; }
            if (rearRightCollider != null) { wheelRPM += Mathf.Abs(rearRightCollider.rpm); wheelCount++; }
        }
        if (driveType == DriveType.FrontWheelDrive || (driveType == DriveType.AllWheelDrive && wheelCount == 0))
        {
            if (frontLeftCollider != null) { wheelRPM += Mathf.Abs(frontLeftCollider.rpm); wheelCount++; }
            if (frontRightCollider != null) { wheelRPM += Mathf.Abs(frontRightCollider.rpm); wheelCount++; }
        }
        if (wheelCount > 0) wheelRPM /= wheelCount;

        float activeRatio = (currentGear == -1) ? reverseGearRatio : gearRatios[Mathf.Clamp(currentGear - 1, 0, numberOfGears - 1)];
        float mechanicalRPM = wheelRPM * activeRatio * finalDriveRatio;

        float clutchFactor = Mathf.Clamp01(currentSpeedKmh / 20f);
        float throttleRPM = idleRPM + Mathf.Abs(forwardInput) * (maxRPM * 0.7f - idleRPM);
        float targetRPM = Mathf.Lerp(throttleRPM, mechanicalRPM, clutchFactor);

        targetRPM = Mathf.Clamp(targetRPM, idleRPM, maxRPM);
        engineRPM = Mathf.Lerp(engineRPM, targetRPM, 12f * Time.fixedDeltaTime);
    }

    private void UpdateAutomaticGearbox()
    {
        if (isShifting || isBurnout) return;

        if (forwardInput < -0.1f && forwardSpeed < 0.5f)
        {
            currentGear = -1; // Reverse
            return;
        }
        else if (forwardInput > 0.1f && forwardSpeed > -0.5f && currentGear == -1)
        {
            currentGear = 1; // 1st gear
            return;
        }

        if (currentGear > 0)
        {
            if (engineRPM > shiftUpRPM && currentGear < numberOfGears && forwardSpeed > 3f)
            {
                currentGear++;
                TriggerGearShift();
            }
            else if (engineRPM < shiftDownRPM && currentGear > 1)
            {
                currentGear--;
                TriggerGearShift();
            }
        }
    }

    private void TriggerGearShift()
    {
        isShifting = true;
        shiftTimer = shiftDuration;
    }

    // =========================================================================
    // DRIVETRAIN TORQUE
    // =========================================================================

    private void HandleDrivetrainTorque()
    {
        float motorTorque = 0f;
        float torqueSign = isModelReversed ? -1f : 1f;

        if (isBurnout)
        {
            motorTorque = motorForce * 1.3f * torqueSign;
            ApplyTorqueToWheels(motorTorque);
            return;
        }

        bool isAcceleratingForward = (forwardInput > 0f && forwardSpeed >= -1f && currentSpeedKmh < maxSpeed);
        bool isAcceleratingReverse = (forwardInput < 0f && forwardSpeed <= 1f && currentSpeedKmh < maxReverseSpeed);

        if (isAcceleratingForward)
        {
            float activeRatio = gearRatios[Mathf.Clamp(currentGear - 1, 0, numberOfGears - 1)];
            float normalizedRPM = Mathf.Clamp01((engineRPM - idleRPM) / (maxRPM - idleRPM));
            float torqueCurve = Mathf.Sin(normalizedRPM * Mathf.PI);
            float torqueFactor = Mathf.Clamp(0.55f + 0.45f * torqueCurve, 0.5f, 1.0f);

            if (isShifting) torqueFactor *= 0.2f;

            // Gear torque factor: 1st gear delivers max torque for punchy launch & burnout,
            // while higher gears maintain sufficient power to overcome high-speed drag up to 180 km/h
            float gearRatioFactor = activeRatio / gearRatios[0];
            float effectiveGearRatio = Mathf.Max(0.42f, gearRatioFactor);

            // Smooth governor taper as vehicle reaches maxSpeed (settles smoothly at 180 km/h)
            float speedHeadroom = Mathf.Clamp01((maxSpeed - currentSpeedKmh) / 12f);

            motorTorque = forwardInput * motorForce * torqueFactor * effectiveGearRatio * speedHeadroom * torqueSign;
        }
        else if (isAcceleratingReverse)
        {
            float revHeadroom = Mathf.Clamp01((maxReverseSpeed - currentSpeedKmh) / 6f);
            motorTorque = forwardInput * motorForce * 0.70f * revHeadroom * torqueSign;
        }

        ApplyTorqueToWheels(motorTorque);
    }

    private void ApplyTorqueToWheels(float totalTorque)
    {
        float frontTorque = 0f;
        float rearTorque = 0f;

        switch (driveType)
        {
            case DriveType.AllWheelDrive:
                frontTorque = totalTorque * frontDriveBias;
                rearTorque = totalTorque * (1f - frontDriveBias);
                break;
            case DriveType.RearWheelDrive:
                rearTorque = totalTorque;
                break;
            case DriveType.FrontWheelDrive:
                frontTorque = totalTorque;
                break;
        }

        if (isHandbraking) rearTorque = 0f;

        if (frontLeftCollider != null) frontLeftCollider.motorTorque = frontTorque * 0.5f;
        if (frontRightCollider != null) frontRightCollider.motorTorque = frontTorque * 0.5f;
        if (rearLeftCollider != null) rearLeftCollider.motorTorque = rearTorque * 0.5f;
        if (rearRightCollider != null) rearRightCollider.motorTorque = rearTorque * 0.5f;
    }

    // =========================================================================
    // BRAKING & HANDBRAKE
    // =========================================================================

    private void HandleBrakingAndHandbrake()
    {
        float frontBrake = 0f;
        float rearBrake = 0f;

        if (isBurnout)
        {
            frontBrake = brakeForce * 1.5f;
            rearBrake = 0f;
        }
        else if (isHandbraking)
        {
            rearBrake = handbrakeForce;
            if (forwardInput < 0f) frontBrake = brakeForce * 0.3f;
        }
        else if (forwardInput < 0f && forwardSpeed > 1f)
        {
            float brakeIntensity = -forwardInput;
            frontBrake = brakeForce * brakeBias * brakeIntensity;
            rearBrake = brakeForce * (1f - brakeBias) * brakeIntensity;
        }
        else if (forwardInput > 0f && forwardSpeed < -1f)
        {
            float brakeIntensity = forwardInput;
            frontBrake = brakeForce * 0.5f * brakeIntensity;
            rearBrake = brakeForce * 0.5f * brakeIntensity;
        }
        else if (Mathf.Abs(forwardInput) < 0.05f && currentSpeedKmh < 1f)
        {
            frontBrake = 300f;
            rearBrake = 300f;
        }

        if (frontLeftCollider != null) frontLeftCollider.brakeTorque = frontBrake;
        if (frontRightCollider != null) frontRightCollider.brakeTorque = frontBrake;
        if (rearLeftCollider != null) rearLeftCollider.brakeTorque = rearBrake;
        if (rearRightCollider != null) rearRightCollider.brakeTorque = rearBrake;
    }

    // =========================================================================
    // DYNAMIC WEIGHT TRANSFER & DRIFT GRIP
    // =========================================================================

    private void ApplyDynamicWeightTransferGrip()
    {
        float targetRearStiffness = baseSidewaysStiffness;
        if (isHandbraking)
        {
            targetRearStiffness = baseSidewaysStiffness * handbrakeRearStiffness;
            currentRearGripMultiplier = targetRearStiffness;
        }
        else
        {
            currentRearGripMultiplier = Mathf.MoveTowards(currentRearGripMultiplier, baseSidewaysStiffness, gripRecoveryRate * Time.fixedDeltaTime);
        }

        UpdateWheelStiffness(frontLeftCollider, baseForwardStiffness, baseSidewaysStiffness, true);
        UpdateWheelStiffness(frontRightCollider, baseForwardStiffness, baseSidewaysStiffness, true);
        UpdateWheelStiffness(rearLeftCollider, baseForwardStiffness, currentRearGripMultiplier, false);
        UpdateWheelStiffness(rearRightCollider, baseForwardStiffness, currentRearGripMultiplier, false);
    }

    private void UpdateWheelStiffness(WheelCollider wc, float baseFwd, float baseSide, bool isFront)
    {
        if (wc == null) return;

        WheelHit hit;
        float loadFactor = 1f;

        if (wc.GetGroundHit(out hit) && weightTransferGripFactor > 0f)
        {
            float cornerMass = rb.mass * 0.25f * 9.81f;
            if (cornerMass > 0f)
            {
                float normalRatio = Mathf.Clamp(hit.force / cornerMass, 0.4f, 1.6f);
                loadFactor = Mathf.Lerp(1f, normalRatio, weightTransferGripFactor);
            }
        }

        WheelFrictionCurve sc = wc.sidewaysFriction;
        sc.stiffness = baseSide * loadFactor;
        wc.sidewaysFriction = sc;
    }

    // =========================================================================
    // ANTI-ROLL BARS & DOWNFORCE
    // =========================================================================

    private void ApplyAntiRollBars()
    {
        if (antiRollForce <= 0f) return;
        ApplyAntiRollBarPair(frontLeftCollider, frontRightCollider);
        ApplyAntiRollBarPair(rearLeftCollider, rearRightCollider);
    }

    private void ApplyAntiRollBarPair(WheelCollider wheelL, WheelCollider wheelR)
    {
        if (wheelL == null || wheelR == null) return;

        WheelHit hit;
        float travelL = 1.0f;
        float travelR = 1.0f;

        bool groundedL = wheelL.GetGroundHit(out hit);
        if (groundedL)
        {
            travelL = (-wheelL.transform.InverseTransformPoint(hit.point).y - wheelL.radius) / wheelL.suspensionDistance;
        }

        bool groundedR = wheelR.GetGroundHit(out hit);
        if (groundedR)
        {
            travelR = (-wheelR.transform.InverseTransformPoint(hit.point).y - wheelR.radius) / wheelR.suspensionDistance;
        }

        float antiRoll = (travelL - travelR) * antiRollForce;

        if (groundedL) rb.AddForceAtPosition(wheelL.transform.up * -antiRoll, wheelL.transform.position);
        if (groundedR) rb.AddForceAtPosition(wheelR.transform.up * antiRoll, wheelR.transform.position);
    }

    private void ApplyDownforce()
    {
        if (downforce > 0f && currentSpeedKmh > 10f)
        {
            rb.AddForce(-transform.up * downforce * (currentSpeedKmh / 100f) * rb.velocity.magnitude);
        }
    }

    // =========================================================================
    // GTA IV CHASSIS BODY 2ND-ORDER HARMONIC OSCILLATOR
    // =========================================================================

    private void SolveChassisOscillator(float dt)
    {
        float latG = LateralG;
        float targetRoll = Mathf.Clamp(-latG * rollSensitivity, -maxRollAngle, maxRollAngle);

        float longG = LongitudinalG;
        float targetPitch = Mathf.Clamp(longG * pitchSensitivity, -maxPitchAngle, maxPitchAngle);

        float targetBounce = CalculateSuspensionBounce();

        float omega = 2f * Mathf.PI * bodyOscillationFrequency;
        float springCoeff = omega * omega;
        float dampingCoeff = 2f * bodyDampingRatio * omega;

        // Solve Roll
        float rollAccel = springCoeff * (targetRoll - currentRollAngle) - dampingCoeff * rollVelocity;
        rollVelocity += rollAccel * dt;
        currentRollAngle += rollVelocity * dt;

        // Solve Pitch
        float pitchAccel = springCoeff * (targetPitch - currentPitchAngle) - dampingCoeff * pitchVelocity;
        pitchVelocity += pitchAccel * dt;
        currentPitchAngle += pitchVelocity * dt;

        // Solve Bounce
        float bounceOmega = omega * 1.4f;
        float bounceSpring = bounceOmega * bounceOmega;
        float bounceDamp = 2f * bodyDampingRatio * bounceOmega;
        float bounceAccel = bounceSpring * (targetBounce - currentBounceOffset) - bounceDamp * bounceVelocity;
        bounceVelocity += bounceAccel * dt;
        currentBounceOffset += bounceVelocity * dt;
    }

    private float CalculateSuspensionBounce()
    {
        int groundedCount = 0;
        float totalCompression = 0f;

        CheckWheelCompression(frontLeftCollider, ref groundedCount, ref totalCompression);
        CheckWheelCompression(frontRightCollider, ref groundedCount, ref totalCompression);
        CheckWheelCompression(rearLeftCollider, ref groundedCount, ref totalCompression);
        CheckWheelCompression(rearRightCollider, ref groundedCount, ref totalCompression);

        if (groundedCount == 0) return 0f;
        float avg = (totalCompression / groundedCount) - suspensionTargetPosition;
        return avg * bounceSensitivity * 0.01f;
    }

    private void CheckWheelCompression(WheelCollider wc, ref int count, ref float total)
    {
        if (wc == null) return;
        WheelHit hit;
        if (wc.GetGroundHit(out hit))
        {
            float comp = (-wc.transform.InverseTransformPoint(hit.point).y - wc.radius) / wc.suspensionDistance;
            total += Mathf.Clamp01(comp);
            count++;
        }
    }

    private void UpdateChassisBodyVisual()
    {
        if (chassisBody == null) return;

        float pitchSign = isModelReversed ? -1f : 1f;
        float rollSign = isModelReversed ? -1f : 1f;

        Quaternion dynamicTilt = Quaternion.Euler(currentPitchAngle * pitchSign, 0f, currentRollAngle * rollSign);
        chassisBody.localRotation = initialBodyRotation * dynamicTilt;
        chassisBody.localPosition = initialBodyPosition + Vector3.up * (currentBounceOffset + chassisStanceOffset);
    }

    // =========================================================================
    // WHEEL VISUAL POSE UPDATES (AXLE-LOCKED, 100% DISTANCE-ACCURATE)
    // =========================================================================

    private void UpdateWheelVisuals()
    {
        float dt = Time.deltaTime;
        if (wheels == null || dt <= 0f) return;

        // Effective world radius of the wheel (local radius * transform scale)
        float colliderRadius = 0.02f;
        foreach (var wh in wheels)
        {
            if (wh.collider != null) { colliderRadius = wh.collider.radius; break; }
        }
        float worldRadius = colliderRadius * transform.lossyScale.y;
        if (worldRadius <= 0.001f) worldRadius = 0.045f;
        float circumference = 2f * Mathf.PI * worldRadius;

        Vector3 carFwd = ForwardDir;

        foreach (var w in wheels)
        {
            if (w.collider == null || w.visualTransform == null) continue;

            // 1. Calculate EXACT ground distance traveled by this wheel
            float distanceDelta = 0f;

            if (isBurnout && (driveType == DriveType.RearWheelDrive || driveType == DriveType.AllWheelDrive))
            {
                // In burnout, drive wheels spin up furiously according to engine RPM
                float burnoutRpm = engineRPM / 3.6f;
                distanceDelta = (burnoutRpm * circumference / 60f) * dt;
            }
            else if (isHandbraking && !w.isFront)
            {
                // Handbrake locks rear wheels completely: 0 rotation!
                distanceDelta = 0f;
            }
            else
            {
                // Physical rolling speed along the ground contact point
                Vector3 wheelContactVelocity = rb.GetPointVelocity(w.collider.transform.position);

                // Wheel rolling forward heading (including steer angle if front)
                float steer = w.isFront ? currentSteerAngle : 0f;
                Vector3 rollHeading = carFwd;
                if (Mathf.Abs(steer) > 0.01f)
                {
                    rollHeading = Quaternion.AngleAxis(steer, transform.up) * carFwd;
                }

                // Linear velocity along the rolling direction
                float forwardRollingVelocity = Vector3.Dot(wheelContactVelocity, rollHeading);
                distanceDelta = forwardRollingVelocity * dt;
            }

            // Delta angle = (distanceDelta / circumference) * 360 degrees
            // 100% accurate: 1m moved = 286.5° turned; stopped = 0° turned
            float angleDelta = (distanceDelta / circumference) * 360f * wheelRotationMultiplier;
            w.spinAngle += angleDelta;
            w.spinAngle %= 360f;

            // 2. Query suspension compression point from WheelCollider
            Vector3 worldPos;
            Quaternion worldRot;
            w.collider.GetWorldPose(out worldPos, out worldRot);

            // 3. Lock wheel strictly on its axle and apply mechanical bump stops!
            Vector3 localPos = w.collider.transform.InverseTransformPoint(worldPos);
            localPos.x = w.initialLocalPos.x; // Lock X to hub offset
            localPos.z = w.initialLocalPos.z; // Lock Z to hub offset

            // Apply visual tuck offset
            float rawY = localPos.y + visualWheelTuckOffset;

            // Mechanical Bump Stop Clamp:
            // Front wheels need firmer protection because steering angles push tire edges into fender curve.
            // In sharp turns, dynamic roll adjustment lowers the bump stop on the rolled side to keep tire clear of tilted fender!
            float maxComp = w.isFront ? maxFrontWheelCompression : maxRearWheelCompression;
            float rollReduction = Mathf.Abs(currentRollAngle) * rollBumpStopAdjustment;
            float effectiveMaxComp = Mathf.Max(0.0004f, maxComp - rollReduction);

            float maxY = w.initialLocalPos.y + effectiveMaxComp;
            float minY = w.initialLocalPos.y - maxWheelDroop;
            localPos.y = Mathf.Clamp(rawY, minY, maxY);

            w.visualTransform.localPosition = localPos;

            // 4. Clean, wobble-free rotation:
            float steerAngle = w.isFront ? currentSteerAngle : 0f;
            Quaternion steerRot = Quaternion.Euler(0f, steerAngle, 0f);
            Quaternion spinRot = Quaternion.Euler(w.spinAngle, 0f, 0f);

            // Multiplying by initialLocalRot preserves the mesh correction angle (-15°/-17°)
            w.visualTransform.localRotation = steerRot * spinRot * w.initialLocalRot;
        }
    }

    // =========================================================================
    // DYNAMIC SKIDMARKS & TIRE SMOKE
    // =========================================================================

    private static Texture2D s_SmokeTexture;
    private static Texture2D GetSmokeTexture()
    {
        if (s_SmokeTexture != null) return s_SmokeTexture;
        int size = 32;
        s_SmokeTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        s_SmokeTexture.name = "Tex_TireSmoke_Puff";
        Color32[] px = new Color32[size * size];
        float center = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(center, center)) / center;
                float a = Mathf.SmoothStep(1f, 0f, d);
                byte alpha = (byte)(Mathf.Clamp01(a) * 255f);
                px[y * size + x] = new Color32(235, 235, 235, alpha);
            }
        }
        s_SmokeTexture.SetPixels32(px);
        s_SmokeTexture.Apply(false, true);
        return s_SmokeTexture;
    }

    private void InitializeSkidmarksAndSmoke()
    {
        if (enableSkidmarks && Skidmarks.Instance == null)
        {
            GameObject skidObj = new GameObject("Skidmarks_Manager");
            Skidmarks sm = skidObj.AddComponent<Skidmarks>();
            sm.markWidth = skidmarkWidth;
        }

        if (enableTireSmoke && wheels != null)
        {
            Material smokeMat = null;
            Shader smokeShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (smokeShader == null) smokeShader = Shader.Find("Particles/Standard Unlit");
            if (smokeShader == null) smokeShader = Shader.Find("Sprites/Default");

            if (smokeShader != null)
            {
                smokeMat = new Material(smokeShader);
                smokeMat.name = "Mat_TireSmoke";
                smokeMat.mainTexture = GetSmokeTexture();
            }

            foreach (var w in wheels)
            {
                if (w.collider == null) continue;

                GameObject smokeObj = new GameObject("TireSmoke_" + (w.visualTransform != null ? w.visualTransform.name : "Wheel"));
                smokeObj.transform.SetParent(w.collider.transform, false);
                smokeObj.transform.localPosition = new Vector3(0, -w.collider.radius * 0.85f, 0);

                ParticleSystem ps = smokeObj.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.startLifetime = 0.75f;
                main.startSpeed = 0.45f;
                main.startSize = 0.055f;
                main.startColor = new Color(0.92f, 0.92f, 0.92f, 0.30f);
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 120;

                var emission = ps.emission;
                emission.rateOverTime = 0f;

                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.012f;

                var sizeOverLifetime = ps.sizeOverLifetime;
                sizeOverLifetime.enabled = true;
                AnimationCurve curve = new AnimationCurve();
                curve.AddKey(0f, 0.6f);
                curve.AddKey(1f, 3.2f);
                sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, curve);

                var colorOverLifetime = ps.colorOverLifetime;
                colorOverLifetime.enabled = true;
                Gradient grad = new Gradient();
                grad.SetKeys(
                    new GradientColorKey[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.95f, 0.95f, 0.95f), 1f) },
                    new GradientAlphaKey[] { new GradientAlphaKey(0.30f, 0f), new GradientAlphaKey(0f, 1f) }
                );
                colorOverLifetime.color = grad;

                var vel = ps.velocityOverLifetime;
                vel.enabled = true;
                vel.y = new ParticleSystem.MinMaxCurve(0.35f);

                if (smokeMat != null)
                {
                    ParticleSystemRenderer psr = smokeObj.GetComponent<ParticleSystemRenderer>();
                    if (psr != null)
                    {
                        psr.material = smokeMat;
                        psr.shadowCastingMode = ShadowCastingMode.Off;
                        psr.receiveShadows = false;
                    }
                }

                w.smokeParticles = ps;
            }
        }
    }

    private void UpdateSkidmarksAndSmoke()
    {
        if (!enableSkidmarks && !enableTireSmoke) return;
        Skidmarks skidManager = Skidmarks.Instance;

        float speed = rb.velocity.magnitude;

        foreach (var w in wheels)
        {
            if (w.collider == null) continue;

            WheelHit hit;
            bool isGrounded = w.collider.GetGroundHit(out hit);

            float skidIntensity = 0f;

            if (isGrounded)
            {
                float latSlip = Mathf.Abs(hit.sidewaysSlip);
                float longSlip = Mathf.Abs(hit.forwardSlip);

                // 1. Burnout: Drive wheels spinning furiously on asphalt
                if (isBurnout && (!w.isFront || driveType == DriveType.AllWheelDrive))
                {
                    skidIntensity = 0.95f;
                }
                // 2. Handbrake: Locked rear wheels dragging on road while moving
                else if (isHandbraking && !w.isFront && speed > 1.2f)
                {
                    skidIntensity = Mathf.Clamp01(speed / 5.5f) * 0.92f;
                }
                // 3. Lateral drifting (powerslide or sharp cornering break of traction)
                else if (latSlip > lateralSlipThreshold && speed > 1.2f)
                {
                    skidIntensity = Mathf.Clamp01((latSlip - lateralSlipThreshold) / 0.50f);
                }
                // 4. Heavy braking / longitudinal lockup
                else if (longSlip > longitudinalSlipThreshold && speed > 2.0f)
                {
                    skidIntensity = Mathf.Clamp01((longSlip - longitudinalSlipThreshold) / 0.40f);
                }
            }

            // Update Skidmarks
            if (enableSkidmarks && skidManager != null)
            {
                if (skidIntensity > 0.05f && isGrounded)
                {
                    w.lastSkidmarkIndex = skidManager.AddSkidMark(hit.point, hit.normal, skidIntensity, w.lastSkidmarkIndex);
                }
                else
                {
                    w.lastSkidmarkIndex = -1;
                }
            }

            // Update Tire Smoke
            if (enableTireSmoke && w.smokeParticles != null)
            {
                var emission = w.smokeParticles.emission;
                if (skidIntensity > 0.20f && isGrounded)
                {
                    emission.rateOverTime = Mathf.Lerp(15f, 75f, skidIntensity);
                }
                else
                {
                    emission.rateOverTime = 0f;
                }
            }
        }
    }

    // =========================================================================
    // AUDIO FEEDBACK
    // =========================================================================

    private void UpdateEngineSound()
    {
        if (audioSource == null) return;

        float rpmFactor = Mathf.Clamp01((engineRPM - idleRPM) / (maxRPM - idleRPM));
        audioSource.pitch = Mathf.Lerp(0.75f, 2.1f, rpmFactor);
    }

    // =========================================================================
    // UTILITIES
    // =========================================================================

    private void ResetOrientation()
    {
        transform.position += Vector3.up * 1.5f;
        transform.rotation = Quaternion.Euler(0f, transform.rotation.eulerAngles.y, 0f);
        rb.velocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
    }

    // =========================================================================
    // ON-SCREEN DEBUG & TELEMETRY HUD
    // =========================================================================

    private void OnGUI()
    {
        if (!showDebugHUD) return;

        int boxWidth = 270;
        int boxHeight = 220;
        Rect boxRect = new Rect(20, Screen.height - boxHeight - 20, boxWidth, boxHeight);

        GUI.color = new Color(0.08f, 0.08f, 0.10f, 0.85f);
        GUI.Box(boxRect, GUIContent.none);
        GUI.color = Color.white;

        GUILayout.BeginArea(new Rect(boxRect.x + 12, boxRect.y + 10, boxWidth - 24, boxHeight - 20));

        GUIStyle headerStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            normal = { textColor = new Color(1f, 0.8f, 0.2f) }
        };
        GUILayout.Label("GTA IV VEHICLE TELEMETRY", headerStyle);

        string gearText = currentGear == -1 ? "R" : (currentGear == 0 ? "N" : currentGear.ToString());
        if (isShifting) gearText += " (Shift)";

        GUILayout.Label($"Speed: {currentSpeedKmh:F0} km/h   |   Gear: [{gearText}]");

        float rpmNormalized = Mathf.Clamp01((engineRPM - idleRPM) / (maxRPM - idleRPM));
        GUILayout.Label($"RPM: {engineRPM:F0} / {maxRPM:F0}");
        Rect rpmBarRect = GUILayoutUtility.GetRect(boxWidth - 24, 10);
        GUI.color = Color.gray;
        GUI.Box(rpmBarRect, GUIContent.none);
        GUI.color = Color.Lerp(Color.green, Color.red, rpmNormalized);
        GUI.Box(new Rect(rpmBarRect.x, rpmBarRect.y, rpmBarRect.width * rpmNormalized, rpmBarRect.height), GUIContent.none);
        GUI.color = Color.white;

        GUILayout.Space(4);

        GUILayout.Label($"Body Roll: {currentRollAngle:F1}°   |   Pitch: {currentPitchAngle:F1}°");
        GUILayout.Label($"Lat G: {LateralG:F2} G   |   Long G: {LongitudinalG:F2} G");

        string status = "";
        if (isBurnout) status += "<color=#ff5533>[BURNOUT]</color> ";
        if (isHandbraking) status += "<color=#ffff33>[HANDBRAKE]</color> ";
        if (string.IsNullOrEmpty(status)) status = "<color=#88ff88>[DRIVING]</color>";

        GUIStyle statusStyle = new GUIStyle(GUI.skin.label) { richText = true };
        GUILayout.Label($"Status: {status}", statusStyle);

        GUIStyle hintStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 10,
            normal = { textColor = new Color(0.7f, 0.7f, 0.7f) }
        };
        GUILayout.Label("[WASD] Drive   [Space] Handbrake   [H] HUD", hintStyle);

        GUILayout.EndArea();
    }
}

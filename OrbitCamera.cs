using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// GTA IV Dynamic Vehicle Chase & Orbit Camera with Comprehensive Speed Effects Suite.
/// 
/// Key Features:
/// 1. GTA IV Follow Framing:
///    - Tight, glued follow distance focused directly on the vehicle trunk/center.
///    - Damped horizontal swing & rotation lag that naturally trails cornering and drifts.
///    - Smooth vertical cushioning that softens road bumps without detaching horizontally.
///    - Responsive 360° mouse look with intelligent auto-return behind vehicle when driving.
/// 
/// 2. Speed Effects Suite:
///    - Elastic Acceleration Recoil: 2nd-order harmonic spring kickback on heavy acceleration,
///      gently pulling back follow distance and snapping back when stabilizing or shifting gears.
///    - Dynamic FOV Expansion: Smooth progressive widening of FOV (from 60° up to 76°) + transient acceleration kick.
///    - URP Volume Post-Processing Modulation: Dynamically scales Chromatic Aberration, Lens Distortion (warp tunnel),
///      and Motion Blur with speed.
///    - Screen-Space Radial Motion Blur & Speed Streaks: 12-tap radial blur emanating outwards from the car
///      with chromatic ray separation and procedural high-speed wind streaks, keeping the car razor-sharp.
///    - High-Speed Mechanical Rumble: Subtle high-frequency Perlin rumble above 80 km/h.
/// </summary>
public class OrbitCamera : MonoBehaviour
{
    [Header("--- Target ---")]
    [Tooltip("Vehicle transform to follow")]
    public Transform vehicle;

    [Header("--- Camera Distance & Height (GTA IV Close View) ---")]
    [Tooltip("Follow distance directly behind vehicle")]
    public float distance = 4.60f;

    [Tooltip("Camera height above vehicle pivot")]
    public float height = 0.88f;

    [Tooltip("Focus point height offset on vehicle (0.32m aligns with car center/trunk at scaled size)")]
    public float lookAtHeightOffset = 0.32f;

    [Header("--- Rotation Lag & Inertia ---")]
    [Tooltip("How smoothly the camera swings behind the vehicle when turning")]
    public float rotationFollowSpeed = 4.0f;

    [Tooltip("Sensitivity of manual mouse orbiting")]
    public float mouseSensitivity = 2.5f;

    [Tooltip("Only auto-return camera behind vehicle when accelerating from a stop (preserves manual viewing angle while driving)")]
    public bool autoReturnOnlyFromStop = true;

    [Tooltip("Speed in km/h above which the vehicle is considered moving")]
    public float movingSpeedThreshold = 4.0f;

    [Tooltip("Rate at which camera returns behind vehicle when starting from stop")]
    public float autoReturnSpeed = 3.0f;

    [Header("--- Pitch Clamp ---")]
    public float minPitch = -8f;
    public float maxPitch = 50f;
    public float defaultPitch = 5.5f;

    [Header("--- Vertical Bump Cushioning ---")]
    [Tooltip("Vertical damping time for softening road bumps without detaching horizontally")]
    public float verticalDamping = 0.06f;

    [Header("--- Elastic Acceleration Recoil ---")]
    [Tooltip("Enable subtle camera pushback/recoil when car accelerates")]
    public bool enableAccelerationRecoil = true;

    [Tooltip("Maximum recoil distance in meters during hard acceleration (subtle GTA IV kick)")]
    public float maxRecoilDistance = 0.48f;

    [Tooltip("Sensitivity of recoil response to longitudinal G-forces")]
    public float recoilSensitivity = 0.45f;

    [Tooltip("Harmonic spring oscillation frequency (higher = crisper snapback)")]
    public float recoilSpringFrequency = 4.2f;

    [Range(0.2f, 1.2f)]
    [Tooltip("Spring damping ratio (0.70 gives smooth, natural springiness without endless bouncing)")]
    public float recoilDamping = 0.72f;

    [Header("--- Dynamic FOV ---")]
    [Tooltip("Enable progressive FOV expansion with vehicle speed")]
    public bool enableDynamicFOV = true;

    [Tooltip("Base FOV when stationary")]
    public float baseFOV = 60f;

    [Tooltip("Maximum FOV at top speed (wide-angle speed rush)")]
    public float maxFOV = 76f;

    [Tooltip("Speed in km/h at which max FOV is reached")]
    public float fovSpeedMax = 180f;

    [Tooltip("Transient punch to FOV during hard acceleration")]
    public float accelerationFOVKick = 3.2f;

    [Header("--- Post-Processing Speed Modulation (URP Volume) ---")]
    [Tooltip("Modulate URP Volume Chromatic Aberration, Lens Distortion and Motion Blur based on speed")]
    public bool enableSpeedPostProcessing = true;

    [Tooltip("Global Volume to modulate. Auto-detected in scene if null.")]
    public Volume volume;

    [Range(0f, 1f)]
    [Tooltip("Max Chromatic Aberration intensity at top speed")]
    public float maxChromaticAberration = 0.75f;

    [Range(-0.5f, 0f)]
    [Tooltip("Max Lens Distortion at top speed (negative values create warp speed tunnel vision)")]
    public float maxLensDistortion = -0.16f;

    [Range(0f, 1f)]
    [Tooltip("Max URP Motion Blur intensity at top speed (low value ensures vehicle stays perfectly crisp)")]
    public float maxMotionBlur = 0.10f;

    [Tooltip("Speed in km/h at which post-processing effects reach maximum intensity")]
    public float postProcessingMaxSpeed = 180f;

    [Header("--- Screen-Space Radial Motion Blur ---")]
    [Tooltip("Enable smooth peripheral radial speed blur with vehicle safe-zone protection")]
    public bool enableRadialBlur = true;

    [Range(0f, 1f)]
    [Tooltip("Maximum radial blur sample stretch intensity (delicate, realistic smear)")]
    public float maxRadialBlurStrength = 0.28f;

    [Range(0.1f, 0.6f)]
    [Tooltip("Inner radius where vehicle remains 100% sharp and unblurred")]
    public float blurInnerRadius = 0.35f;

    [Range(0.5f, 1.2f)]
    [Tooltip("Outer radius where radial blur reaches full intensity")]
    public float blurOuterRadius = 0.88f;

    [Tooltip("Minimum speed in km/h to start rendering radial blur")]
    public float radialBlurMinSpeed = 25f;

    [Header("--- High-Speed Camera Rumble ---")]
    [Tooltip("Subtle mechanical camera vibration at high speeds")]
    public bool enableSpeedRumble = true;

    [Tooltip("Speed in km/h to trigger camera rumble")]
    public float rumbleMinSpeed = 75f;

    [Tooltip("Max rumble offset amplitude in meters")]
    public float maxRumbleAmplitude = 0.024f;

    [Header("--- Camera Collision & Clipping Prevention ---")]
    [Tooltip("Enable collision avoidance with city environment, walls and obstacles")]
    public bool enableCollision = true;

    [Tooltip("Layers to test for camera collision (ignores vehicle automatically)")]
    public LayerMask collisionMask = ~0;

    [Tooltip("Probe sphere radius for obstacle detection (small radius avoids ground glitches)")]
    public float collisionRadius = 0.16f;

    [Tooltip("Strict minimum distance from vehicle pivot (never penetrates the car body)")]
    public float minCollisionDistance = 3.20f;

    [Tooltip("Smooth time when camera is pushed in or pulled out by obstacles")]
    public float collisionSmoothTime = 0.12f;

    [Tooltip("Height of raycast origin above car center (keeps ray safely above hood and ground)")]
    public float castOriginHeight = 0.56f;

    // Runtime state
    private Camera cam;
    private Rigidbody vehicleRb;
    private CarController carController;

    private float currentYaw;
    private float currentPitch;
    private float mouseIdleTimer;
    private float smoothedTargetY;
    private float verticalVelocity;

    // Relative orbit angle & standstill auto-return state
    private float orbitOffsetYaw;
    private bool wasStationary = true;

    // Collision smoothing state
    private float currentCollisionDistance;
    private float collisionVelocity;

    // Elastic recoil spring state
    private float currentRecoilOffset;
    private float recoilVelocity;

    // Post-processing components
    private ChromaticAberration chromaticAberration;
    private LensDistortion lensDistortion;
    private MotionBlur motionBlur;

    // Radial blur overlay
    private GameObject blurQuad;
    private MeshRenderer blurRenderer;
    private Material blurMaterial;

    private void Start()
    {
        cam = GetComponent<Camera>();

        // Ensure camera is detached from vehicle hierarchy to avoid parent scale distortion
        if (transform.parent != null)
        {
            transform.SetParent(null);
        }

        currentPitch = defaultPitch;

        if (vehicle != null)
        {
            vehicleRb = vehicle.GetComponent<Rigidbody>();
            carController = vehicle.GetComponent<CarController>();

            Vector3 forward = vehicle.forward;
            if (carController != null && carController.isModelReversed)
            {
                forward = -vehicle.forward;
            }

            currentYaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            orbitOffsetYaw = 0f;
            wasStationary = true;
            smoothedTargetY = vehicle.position.y + lookAtHeightOffset;

            // Initial position firmly behind vehicle
            Vector3 initPivot = new Vector3(vehicle.position.x, smoothedTargetY, vehicle.position.z);
            Quaternion initRot = Quaternion.Euler(currentPitch, currentYaw, 0f);
            transform.position = initPivot + initRot * new Vector3(0f, height - lookAtHeightOffset, -distance);
            transform.rotation = initRot;
            currentCollisionDistance = distance;
        }

        InitializePostProcessing();
        InitializeRadialBlurOverlay();

        Cursor.visible = false;
        Cursor.lockState = CursorLockMode.Locked;
    }

    private void InitializePostProcessing()
    {
        if (volume == null)
        {
            volume = FindObjectOfType<Volume>();
        }

        if (volume != null && volume.profile != null)
        {
            volume.profile.TryGet(out chromaticAberration);
            volume.profile.TryGet(out lensDistortion);
            volume.profile.TryGet(out motionBlur);

            if (chromaticAberration != null)
            {
                chromaticAberration.active = true;
                chromaticAberration.intensity.overrideState = true;
                chromaticAberration.intensity.value = 0f;
            }

            if (lensDistortion != null)
            {
                lensDistortion.active = true;
                lensDistortion.intensity.overrideState = true;
                lensDistortion.intensity.value = 0f;
            }

            if (motionBlur != null)
            {
                motionBlur.active = true;
                motionBlur.intensity.overrideState = true;
                motionBlur.intensity.value = 0f;
            }
        }
    }

    private void InitializeRadialBlurOverlay()
    {
        if (!enableRadialBlur || cam == null) return;

        Shader blurShader = Shader.Find("Hidden/SpeedRadialBlur");
        if (blurShader == null)
        {
            Debug.LogWarning("[OrbitCamera] 'Hidden/SpeedRadialBlur' shader not found. Radial blur overlay disabled.");
            return;
        }

        blurMaterial = new Material(blurShader);
        blurQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        blurQuad.name = "SpeedRadialBlurOverlay";
        blurQuad.transform.SetParent(transform, false);

        // Remove collider
        Collider col = blurQuad.GetComponent<Collider>();
        if (col != null) Destroy(col);

        blurRenderer = blurQuad.GetComponent<MeshRenderer>();
        blurRenderer.material = blurMaterial;
        blurRenderer.shadowCastingMode = ShadowCastingMode.Off;
        blurRenderer.receiveShadows = false;
        blurRenderer.lightProbeUsage = LightProbeUsage.Off;
        blurRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        blurRenderer.enabled = false;
    }

    private void Update()
    {
        // Toggle cursor lock with Escape
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            Cursor.visible = !Cursor.visible;
            Cursor.lockState = Cursor.visible ? CursorLockMode.None : CursorLockMode.Locked;
        }

        // Quick recenter shortcut: pressing 'C' or middle-click recenters camera behind vehicle
        if (Input.GetKeyDown(KeyCode.C) || Input.GetMouseButtonDown(2))
        {
            orbitOffsetYaw = 0f;
            currentPitch = defaultPitch;
        }

        float mouseX = Input.GetAxis("Mouse X");
        float mouseY = Input.GetAxis("Mouse Y");

        if (Mathf.Abs(mouseX) > 0.01f || Mathf.Abs(mouseY) > 0.01f)
        {
            mouseIdleTimer = 0f;
            currentYaw += mouseX * mouseSensitivity;
            currentPitch -= mouseY * mouseSensitivity;
            currentPitch = Mathf.Clamp(currentPitch, minPitch, maxPitch);

            // Maintain player's chosen viewing angle relative to the vehicle heading
            if (vehicle != null)
            {
                Vector3 forward = vehicle.forward;
                if (carController != null && carController.isModelReversed) forward = -vehicle.forward;
                float vehYaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
                orbitOffsetYaw = Mathf.DeltaAngle(vehYaw, currentYaw);
            }
        }
        else
        {
            mouseIdleTimer += Time.deltaTime;
        }
    }

    private void LateUpdate()
    {
        if (vehicle == null) return;

        float dt = Time.deltaTime;
        float speedKmh = vehicleRb != null ? vehicleRb.velocity.magnitude * 3.6f : 0f;

        // Vehicle forward direction (accounting for reversed model)
        Vector3 vehicleForward = vehicle.forward;
        if (carController != null && carController.isModelReversed)
        {
            vehicleForward = -vehicle.forward;
        }
        float vehicleYaw = Mathf.Atan2(vehicleForward.x, vehicleForward.z) * Mathf.Rad2Deg;

        // Standstill vs driving detection:
        // Auto-return behind vehicle ONLY when starting from a standstill.
        // When driving, the player's manual viewing angle (looking at front, side, etc.) is preserved!
        bool isStationary = speedKmh < movingSpeedThreshold;
        if (wasStationary && speedKmh >= movingSpeedThreshold)
        {
            // Accelerating away from a stop: smoothly align camera behind vehicle
            orbitOffsetYaw = Mathf.LerpAngle(orbitOffsetYaw, 0f, autoReturnSpeed * dt * 2.5f);
            if (Mathf.Abs(orbitOffsetYaw) < 0.5f) orbitOffsetYaw = 0f;
            currentPitch = Mathf.Lerp(currentPitch, defaultPitch, autoReturnSpeed * dt);
        }

        if (isStationary)
        {
            wasStationary = true;
        }
        else if (speedKmh > movingSpeedThreshold + 3.0f)
        {
            wasStationary = false;
        }

        // Target follow yaw: vehicle heading + player's chosen orbit offset
        // (Allows driving at 180 km/h while looking at the car from the front without camera snapping back!)
        float targetYaw = vehicleYaw + orbitOffsetYaw;

        // Dynamic drift trailing: when looking from behind (within ±35° of rear) and sliding in a drift
        if (Mathf.Abs(orbitOffsetYaw) < 35f && vehicleRb != null && vehicleRb.velocity.magnitude > 2.5f)
        {
            float forwardDot = Vector3.Dot(vehicleRb.velocity.normalized, vehicleForward);
            if (forwardDot > 0.5f)
            {
                float velYaw = Mathf.Atan2(vehicleRb.velocity.x, vehicleRb.velocity.z) * Mathf.Rad2Deg;
                targetYaw = Mathf.LerpAngle(targetYaw, velYaw, 0.25f);
            }
        }

        currentYaw = Mathf.LerpAngle(currentYaw, targetYaw, rotationFollowSpeed * dt);

        // Smooth vertical pivot to cushion bumps, but track X and Z immediately (no horizontal drag detachment!)
        float rawTargetY = vehicle.position.y + lookAtHeightOffset;
        smoothedTargetY = Mathf.SmoothDamp(smoothedTargetY, rawTargetY, ref verticalVelocity, verticalDamping);
        Vector3 targetPivot = new Vector3(vehicle.position.x, smoothedTargetY, vehicle.position.z);

        // Rotation & body roll response
        Quaternion targetRotation = Quaternion.Euler(currentPitch, currentYaw, 0f);
        if (carController != null)
        {
            float rollLag = -carController.CurrentRoll * 0.15f;
            targetRotation *= Quaternion.Euler(0f, 0f, rollLag);
        }

        // 1. ELASTIC ACCELERATION RECOIL SPRING (Subtle pushback on heavy throttle)
        UpdateElasticRecoil(dt);

        // Target follow distance with recoil (clamped above minCollisionDistance)
        float targetDistance = Mathf.Max(minCollisionDistance, distance + currentRecoilOffset);
        float safeDistance = targetDistance;

        // Desired unoccluded position
        Vector3 offset = targetRotation * new Vector3(0f, height - lookAtHeightOffset, -targetDistance);
        Vector3 unoccludedPos = targetPivot + offset;

        // Camera collision avoidance (100% vehicle-immune, smoothly damped, no clipping or jumping)
        if (enableCollision)
        {
            // Cast from an elevated anchor safely above the vehicle trunk/roof to unoccludedPos
            Vector3 castOrigin = targetPivot + Vector3.up * castOriginHeight;
            Vector3 castTarget = unoccludedPos + Vector3.up * (collisionRadius * 0.5f);
            Vector3 castDir = (castTarget - castOrigin).normalized;
            float castLength = Vector3.Distance(castOrigin, castTarget);

            RaycastHit[] hits = Physics.SphereCastAll(castOrigin, collisionRadius, castDir, castLength, collisionMask, QueryTriggerInteraction.Ignore);

            float nearestHitDist = castLength;
            bool hitObstacle = false;

            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit h = hits[i];
                if (h.collider == null) continue;

                // STRICTLY IGNORE the vehicle itself and all its components/colliders!
                if (h.collider.transform.IsChildOf(vehicle) || h.collider.transform.root == vehicle.root) continue;
                if (vehicleRb != null && h.collider.attachedRigidbody == vehicleRb) continue;
                if (h.collider.isTrigger) continue;

                // Ignore ground contacts directly under the car
                if (h.point.y < vehicle.position.y + 0.16f) continue;

                if (h.distance < nearestHitDist)
                {
                    nearestHitDist = h.distance;
                    hitObstacle = true;
                }
            }

            if (hitObstacle)
            {
                float hitRatio = Mathf.Clamp01((nearestHitDist - collisionRadius) / castLength);
                safeDistance = Mathf.Clamp(targetDistance * hitRatio, minCollisionDistance, targetDistance);
            }
        }

        // Smooth collision distance transitions:
        // Pushes in rapidly if a wall is hit (0.04s) to avoid wall clipping, releases out smoothly (collisionSmoothTime)
        if (safeDistance < currentCollisionDistance)
        {
            currentCollisionDistance = Mathf.SmoothDamp(currentCollisionDistance, safeDistance, ref collisionVelocity, 0.04f);
        }
        else
        {
            currentCollisionDistance = Mathf.SmoothDamp(currentCollisionDistance, safeDistance, ref collisionVelocity, collisionSmoothTime);
        }
        currentCollisionDistance = Mathf.Max(minCollisionDistance, currentCollisionDistance);

        // Desired follow position with safe, smoothed distance
        Vector3 finalOffset = targetRotation * new Vector3(0f, height - lookAtHeightOffset, -currentCollisionDistance);
        Vector3 desiredPosition = targetPivot + finalOffset;

        // Ground clearance safeguard: ensure camera never dips below the asphalt surface
        if (Physics.Raycast(desiredPosition + Vector3.up * 2f, Vector3.down, out RaycastHit roadHit, 4f, collisionMask, QueryTriggerInteraction.Ignore))
        {
            if (!roadHit.collider.transform.IsChildOf(vehicle) && (vehicleRb == null || roadHit.collider.attachedRigidbody != vehicleRb))
            {
                float minGroundY = roadHit.point.y + 0.36f;
                if (desiredPosition.y < minGroundY)
                {
                    desiredPosition.y = minGroundY;
                }
            }
        }

        // 2. HIGH-SPEED CAMERA RUMBLE (Vibration on extreme velocity)
        if (enableSpeedRumble && speedKmh > rumbleMinSpeed)
        {
            float rumbleFactor = Mathf.Clamp01((speedKmh - rumbleMinSpeed) / 75f);
            float t = Time.time * 28f;
            float rx = (Mathf.PerlinNoise(t, 0.25f) - 0.5f) * 2f;
            float ry = (Mathf.PerlinNoise(0.75f, t) - 0.5f) * 2f;
            Vector3 rumble = (targetRotation * new Vector3(rx, ry, 0f)) * (maxRumbleAmplitude * rumbleFactor);
            desiredPosition += rumble;
        }

        // Apply transform
        transform.position = desiredPosition;
        transform.rotation = targetRotation;

        // 3. DYNAMIC FOV EXPANSION
        UpdateDynamicFOV(speedKmh, dt);

        // 4. URP VOLUME POST-PROCESSING (Chromatic Aberration, Lens Distortion, Motion Blur)
        UpdateSpeedPostProcessing(speedKmh, dt);

        // 5. SCREEN-SPACE RADIAL MOTION BLUR OVERLAY
        UpdateRadialBlurOverlay(speedKmh);
    }

    private void UpdateElasticRecoil(float dt)
    {
        if (enableAccelerationRecoil && carController != null && dt > 0f)
        {
            float longG = carController.LongitudinalG;
            float targetRecoil = 0f;

            // Positive longitudinal G = forward acceleration
            if (longG > 0.08f)
            {
                targetRecoil = Mathf.Clamp(longG * recoilSensitivity, 0f, maxRecoilDistance);
            }
            // Negative longitudinal G = braking (subtle forward compression)
            else if (longG < -0.15f)
            {
                targetRecoil = Mathf.Clamp(longG * recoilSensitivity * 0.35f, -0.14f, 0f);
            }

            // 2nd-order damped harmonic oscillator: F = -k*x - c*v
            float omega = 2f * Mathf.PI * recoilSpringFrequency;
            float springForce = (omega * omega) * (targetRecoil - currentRecoilOffset) - (2f * recoilDamping * omega) * recoilVelocity;

            recoilVelocity += springForce * dt;
            currentRecoilOffset += recoilVelocity * dt;
            currentRecoilOffset = Mathf.Clamp(currentRecoilOffset, -0.18f, maxRecoilDistance * 1.25f);
        }
        else
        {
            currentRecoilOffset = Mathf.MoveTowards(currentRecoilOffset, 0f, 2.5f * dt);
        }
    }

    private void UpdateDynamicFOV(float speedKmh, float dt)
    {
        if (!enableDynamicFOV || cam == null) return;

        float speedRatio = Mathf.Clamp01(speedKmh / fovSpeedMax);
        // Quadratic curve: subtle expansion at city cruising speeds, dramatic tunnel vision at highway speed
        float fovCurve = speedRatio * speedRatio;

        // Transient acceleration punch to FOV
        float accelKick = 0f;
        if (carController != null && carController.LongitudinalG > 0.1f)
        {
            accelKick = Mathf.Clamp01(carController.LongitudinalG * 0.75f) * accelerationFOVKick;
        }

        float targetFOV = Mathf.Lerp(baseFOV, maxFOV, fovCurve) + accelKick;
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFOV, 4.2f * dt);
    }

    private void UpdateSpeedPostProcessing(float speedKmh, float dt)
    {
        if (!enableSpeedPostProcessing) return;

        float speedRatio = Mathf.Clamp01(speedKmh / postProcessingMaxSpeed);
        float speedFactor = speedRatio * speedRatio;

        // Additional chromatic spike during sudden high-G acceleration
        float accelSpike = 0f;
        if (carController != null && carController.LongitudinalG > 0.25f)
        {
            accelSpike = Mathf.Clamp01(carController.LongitudinalG * 0.35f);
        }

        if (chromaticAberration != null)
        {
            float targetChrom = Mathf.Clamp01(Mathf.Lerp(0f, maxChromaticAberration, speedFactor) + accelSpike);
            chromaticAberration.intensity.value = Mathf.Lerp(chromaticAberration.intensity.value, targetChrom, 5f * dt);
        }

        if (lensDistortion != null)
        {
            float targetDistortion = Mathf.Lerp(0f, maxLensDistortion, speedFactor);
            lensDistortion.intensity.value = Mathf.Lerp(lensDistortion.intensity.value, targetDistortion, 4f * dt);
        }

        if (motionBlur != null)
        {
            float targetMB = Mathf.Lerp(0f, maxMotionBlur, speedRatio);
            motionBlur.intensity.value = Mathf.Lerp(motionBlur.intensity.value, targetMB, 4f * dt);
        }
    }

    private void UpdateRadialBlurOverlay(float speedKmh)
    {
        if (!enableRadialBlur || blurQuad == null || blurRenderer == null || blurMaterial == null || cam == null)
            return;

        if (speedKmh >= radialBlurMinSpeed)
        {
            blurRenderer.enabled = true;

            // Fit quad precisely to camera frustum just in front of near clip plane
            float dist = cam.nearClipPlane + 0.012f;
            float halfFovRad = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
            float quadH = 2.0f * dist * Mathf.Tan(halfFovRad);
            float quadW = quadH * cam.aspect;

            blurQuad.transform.localPosition = new Vector3(0f, 0f, dist);
            blurQuad.transform.localRotation = Quaternion.identity;
            blurQuad.transform.localScale = new Vector3(quadW * 1.05f, quadH * 1.05f, 1f);

            // Compute vehicle's screen viewport position as the radial focus center
            Vector3 vehicleFocusWorld = new Vector3(vehicle.position.x, smoothedTargetY, vehicle.position.z);
            Vector3 viewportCenter = cam.WorldToViewportPoint(vehicleFocusWorld);
            blurMaterial.SetVector("_BlurCenter", new Vector4(viewportCenter.x, viewportCenter.y, 0f, 0f));

            // Intensity curve
            float speedRatio = Mathf.Clamp01((speedKmh - radialBlurMinSpeed) / (postProcessingMaxSpeed - radialBlurMinSpeed));
            float curveRatio = speedRatio * speedRatio;

            float blurStrength = Mathf.Lerp(0f, maxRadialBlurStrength, curveRatio);
            float speedAlpha = Mathf.Lerp(0f, 1f, speedRatio * 1.2f);
            float chromaticShift = Mathf.Lerp(0.003f, 0.020f, speedRatio);
            float vignetteStrength = Mathf.Lerp(0f, 0.75f, curveRatio);

            blurMaterial.SetFloat("_BlurStrength", blurStrength);
            blurMaterial.SetFloat("_SpeedAlpha", Mathf.Clamp01(speedAlpha));
            blurMaterial.SetFloat("_InnerRadius", blurInnerRadius);
            blurMaterial.SetFloat("_OuterRadius", blurOuterRadius);
            blurMaterial.SetFloat("_AspectCorrection", cam.aspect);
            blurMaterial.SetFloat("_ChromaticSeparation", chromaticShift);
            blurMaterial.SetFloat("_VignetteStrength", vignetteStrength);
        }
        else
        {
            blurRenderer.enabled = false;
        }
    }

    private void OnDestroy()
    {
        if (blurQuad != null)
        {
            Destroy(blurQuad);
        }
        if (blurMaterial != null)
        {
            Destroy(blurMaterial);
        }
    }
}

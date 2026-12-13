using UnityEngine;
using System.Collections;
using Fusion;
using Cinemachine;
using Fusion.Addons.Physics;

public enum GrabState : byte
{
    None,
    Holding,
    Charging,
    Swinging
}

public class NetworkPlayer : NetworkBehaviour, IPlayerLeft
{

    public static NetworkPlayer Local { get; set; }
    
    [SerializeField] Rigidbody rigidbody3D;

    [SerializeField] NetworkRigidbody3D networkRigidbody3D;

    [SerializeField] ConfigurableJoint mainJoint;

    Vector2 moveInputVector = Vector2.zero;

    public float maxSpeed = 2f;

    bool isGrounded = false;

    public bool IsActiveRagdoll  => !isKnockedDown;

    [SerializeField] float minRagdollTime = 3f;

    [Header("Health")]
    //Each press of the get up button shortens the time on the floor
    [SerializeField] float getUpTapTime = 0.3f;
    [SerializeField] float invulnerableAfterGetUp = 1f;
    [SerializeField] int fallDamage = 30;

    PlayerHealth playerHealth;
    PlayerInventory playerInventory;
    BoxingCombat boxingCombat;

    public HandGrabHandler[] Hands => handGrabHandlers;

    //Set from Update and cleared when the input is sent, so short taps between ticks are not lost
    bool isJumpButtonPressed = false;
    bool isPushButtonPressed = false;
    bool isReviveButtonPressed = false;
    bool isGrabButtonPressed = false;
    bool isThrowButtonHeld = false;
    bool isThrowSecondButtonHeld = false;
    bool isSwapPocket1Pressed = false;
    bool isSwapPocket2Pressed = false;

    RaycastHit[] raycastHits = new RaycastHit[10];

    [SerializeField] private SyncPhysicsObject[] syncPhysicsObjects;

    [SerializeField] private Animator animator;

    [Header("Grab and throw")]
    [SerializeField] private HandGrabHandler[] handGrabHandlers;

    [SerializeField] float minThrowSpeed = 4f;
    [SerializeField] float maxThrowSpeed = 16f;
    [SerializeField] float throwChargeTime = 1.2f;
    [SerializeField] float throwPitch = 30f;

    [Header("Aim")]
    [SerializeField] float aimTurnSpeed = 450f;

    //Arm swing, angles in degrees and times in seconds
    [SerializeField] float windupAngle = 100f;
    [SerializeField] float followThroughAngle = 80f;
    [SerializeField] float windupTime = 0.2f;
    [SerializeField] float swingTime = 0.14f;
    [SerializeField] float releasePoint = 0.6f;
    [SerializeField] float followThroughTime = 0.15f;
    [SerializeField] float swingSpring = 400f;
    [SerializeField] float swingDamper = 40f;
    [SerializeField] float swingMaxAngularVelocity = 40f;

    //Cinemachine
    CinemachineVirtualCamera cinemachineVirtualCamera;
    Camera inputCamera;


    //Networked array to store the rotations of the sync physics objects
    [Networked, Capacity(10)] public NetworkArray<Quaternion> networkPhysicsSyncedRotations { get; }

    [Networked] public float networkedMovementSpeed { get; set; }
    [Networked] public NetworkBool IsBot { get; set; }
    [Networked] public int BotProfileSeed { get; set; }
    float botNextGrabTime;
    public void SetAsBot()
    {
        IsBot = true;
        BotProfileSeed = Random.Range(1, int.MaxValue);
    }

    //Grab and throw state, decided by the host
    [Networked] public GrabState grabState { get; set; }
    [Networked] public float throwCharge { get; set; }
    [Networked] public byte heldHandIndex { get; set; }
    [Networked] public NetworkId heldObjectId { get; set; }

    //Flat world direction (x, z) of the current throw, zero while not charging. Set by the host from the aim input or auto-aim
    [Networked] public Vector2 throwAim { get; set; }

    //Knockdown state, decided by the host
    [Networked] public NetworkBool isKnockedDown { get; set; }
    [Networked] public TickTimer getUpTimer { get; set; }

    //Buttons from the last input, used to find which ones were just pressed
    [Networked] NetworkButtons previousButtons { get; set; }
    [Networked] NetworkBool jumpNeedsLanding { get; set; }
    [Networked] TickTimer jumpRearmDelay { get; set; }
    [Networked] TickTimer pushCooldown { get; set; }
    readonly Collider[] pushHits = new Collider[64];
    [SerializeField] float pushRange = 2.2f;
    [SerializeField] float pushSpeedChange = 3f;
    [SerializeField] float pushCooldownSeconds = 0.7f;

    //Only used by the host
    bool hasReleasedThrow = false;
    float swingTimer = 0f;
    float windupSign = 1f;
    Vector3 swingAxis = Vector3.right;
    Vector3 swingThrowVelocity = Vector3.zero;

    float startSlerpPositionSpring = 0.0f;

    
    
    void Start()
    {
        startSlerpPositionSpring = mainJoint.slerpDrive.positionSpring;
    }
    
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Awake()
    {
        //seach for SyncPhysicsObjects in children and add them to the list
        if(syncPhysicsObjects.Length == 0)
            syncPhysicsObjects = GetComponentsInChildren<SyncPhysicsObject>();

        if(handGrabHandlers.Length == 0)
            handGrabHandlers = GetComponentsInChildren<HandGrabHandler>();

        playerHealth = GetComponent<PlayerHealth>();
        playerInventory = GetComponent<PlayerInventory>();
        boxingCombat = GetComponent<BoxingCombat>();
        ConfigureCharacterPhysics();

    }

    // Update is called once per frame
    void Update()
    {
        if (MatchPauseMenu.IsOpen)
        {
            moveInputVector = Vector2.zero;
            isJumpButtonPressed = isPushButtonPressed = isReviveButtonPressed = isGrabButtonPressed = false;
            isThrowButtonHeld = isThrowSecondButtonHeld = isSwapPocket1Pressed = isSwapPocket2Pressed = false;
            return;
        }
        //move input
        moveInputVector.x = Input.GetAxis("Horizontal");
        moveInputVector.y = Input.GetAxis("Vertical");

        isJumpButtonPressed |= Input.GetKey(KeyCode.Space);
        isPushButtonPressed |= Input.GetKey(KeyCode.E);
        isReviveButtonPressed |= Input.GetKey(KeyCode.R);
        isGrabButtonPressed |= Input.GetKey(KeyCode.G);
        isThrowButtonHeld |= Input.GetKey(KeyCode.F);
        isThrowSecondButtonHeld |= Input.GetKey(KeyCode.T);
        isSwapPocket1Pressed |= Input.GetKey(KeyCode.Z);
        isSwapPocket2Pressed |= Input.GetKey(KeyCode.X);

    }



    Rigidbody[] characterBodies;

    void ConfigureCharacterPhysics()
    {
        characterBodies = GetComponentsInChildren<Rigidbody>();
        foreach (var body in characterBodies)
        {
            if (body.isKinematic) continue;
            body.solverIterations = Mathf.Max(body.solverIterations, 12);
            body.solverVelocityIterations = Mathf.Max(body.solverVelocityIterations, 8);
            body.maxDepenetrationVelocity = Mathf.Min(body.maxDepenetrationVelocity, 3f);
            body.collisionDetectionMode = body == rigidbody3D
                ? CollisionDetectionMode.ContinuousDynamic
                : CollisionDetectionMode.ContinuousSpeculative;
        }
    }

    public void DropItemsForBoxing()
    {
        if (HasStateAuthority) DropHeldObject();
    }

    public void ApplyBoxingImpulse(Vector3 velocityChange)
    {
        if (!HasStateAuthority) return;
        OnPlayerBodyPartHit();
        if (!IsEliminated) getUpTimer = TickTimer.CreateFromSeconds(Runner, minRagdollTime);
        foreach (var body in characterBodies)
            if (body != null && !body.isKinematic) body.AddForce(velocityChange, ForceMode.VelocityChange);
    }

    void ApplyJumpImpulse()
    {
        float totalMass = 0f;
        foreach (var body in characterBodies)
            if (body != null && !body.isKinematic) totalMass += body.mass;
        if (totalMass <= 0f) return;
        // Give the linked bodies equal takeoff velocity without stretching their joints.
        foreach (var body in characterBodies)
            if (body != null && !body.isKinematic)
                body.AddForce(Vector3.up * (20f * body.mass / totalMass), ForceMode.Impulse);
    }

    public override void FixedUpdateNetwork()
    {
        
        Vector3 localVelocityForward = Vector3.zero;
        float localForwardVelocity = 0f;
        
        if(Object.HasInputAuthority || Object.HasStateAuthority)
        {
            //Assume that we are not grounded
            isGrounded = false;

            //Check if we are grounded
            int numberOfHits = Physics.SphereCastNonAlloc(transform.position, 0.1f, Vector3.down, raycastHits, 0.5f, ~0, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < numberOfHits; i++)
            {
                //ignore self hits
                Collider hitCollider = raycastHits[i].collider;
                if (hitCollider == null || hitCollider.transform.IsChildOf(transform))
                    continue;
                // Walls and overhead contacts do not count as a surface underfoot.
                if (Vector3.Dot(raycastHits[i].normal, Vector3.up) < 0.5f)
                    continue;

                isGrounded = true;
                break;
            }

            // The probe can keep seeing the ground throughout a short jump.
            // Rearm once takeoff has had time to begin and the player is back
            // over a walkable surface while no longer rising.
            if (jumpNeedsLanding && jumpRearmDelay.Expired(Runner) && isGrounded && rigidbody3D.linearVelocity.y <= 0.05f)
            {
                if (Object.HasStateAuthority && !IsEliminated)
                    RPC_PlayJumpLandingFeedback(true, (byte)Random.Range(1, 12), transform.position);
                jumpNeedsLanding = false;
                jumpRearmDelay = TickTimer.None;
            }

            //apply extra gravity to character to make it less floaty
            if(!isGrounded)
                rigidbody3D.AddForce(Vector3.down * 10f);

            
            localVelocityForward = transform.forward * Vector3.Dot(transform.forward, rigidbody3D.linearVelocity);
            localForwardVelocity = localVelocityForward.magnitude;

            
        }
        
        NetworkInputData networkInputData;
        bool hasInput;
        if (IsBot && Object.HasStateAuthority)
        {
            networkInputData = GetBotInput();
            hasInput = true;
        }
        else hasInput = GetInput(out networkInputData);
        if (boxingCombat != null && boxingCombat.IsHeld) hasInput = false;

        if(hasInput)
            lastAimInput = networkInputData.aimInput;

        //Without input nothing is pressed and held buttons stay as they were
        NetworkButtons buttons = hasInput ? networkInputData.buttons : previousButtons;
        NetworkButtons pressedButtons = buttons.GetPressed(previousButtons);

        previousButtons = buttons;

        if(hasInput)
        {
            float inputMagnitude = networkInputData.movementInput.magnitude;

            if(!isKnockedDown)
            {
                if (inputMagnitude != 0f)
                {
                    Quaternion desireDirection = Quaternion.LookRotation(new Vector3(networkInputData.movementInput.x, 0f, networkInputData.movementInput.y * -1f), transform.up);

                    mainJoint.targetRotation = Quaternion.RotateTowards(mainJoint.targetRotation, desireDirection, Runner.DeltaTime * 300f);

                    

                    if (localForwardVelocity < maxSpeed)
                    {
                        rigidbody3D.AddForce(transform.forward * inputMagnitude * 30f);
                    }

                    
                }
                if (pressedButtons.IsSet(InputButton.Jump) && isGrounded && !jumpNeedsLanding)
                {
                    jumpNeedsLanding = true;
                    jumpRearmDelay = TickTimer.CreateFromSeconds(Runner, 0.2f);
                    ApplyJumpImpulse();
                    if (Object.HasStateAuthority)
                        RPC_PlayJumpLandingFeedback(false, (byte)Random.Range(1, 9), transform.position);
                }
            }
            else
            {
                if(pressedButtons.IsSet(InputButton.Revive))
                    ShortenGetUpTime(getUpTapTime);
                
            }

            

            
        }

        if(Object.HasStateAuthority)
        {
            networkedMovementSpeed = localForwardVelocity * 0.4f;

            //Get up on our own once the time on the floor is over, eliminated players stay down
            if(isKnockedDown && !IsEliminated && getUpTimer.Expired(Runner) && (boxingCombat == null || !boxingCombat.IsHeld))
                MakeActiveRagdoll();

            bool boxingHandlesInput = boxingCombat != null && boxingCombat.TickCombat(buttons, pressedButtons);
            if(!IsEliminated)
            {
                if (!boxingHandlesInput) UpdateGrab(buttons, pressedButtons);
                else foreach (var hand in handGrabHandlers) hand.Tick(Runner.DeltaTime);
                if (!isKnockedDown && pressedButtons.IsSet(InputButton.Push) && pushCooldown.ExpiredOrNotRunning(Runner))
                    PushNearbyProp();
            }

            if (playerInventory != null && !IsBot)
            {
                bool canPreview = !IsEliminated && !isKnockedDown && grabState == GrabState.None && RoundManager.CanTakeDamage &&
                    (boxingCombat == null || (!boxingCombat.Equipped && !boxingCombat.IsHeld));
                if (!canPreview || Runner.Tick.Raw % 6 == 0) playerInventory.UpdateGrabPreview(canPreview);
            }

            //update the joint rotation based on the animation
            for (int i = 0; i < syncPhysicsObjects.Length; i++)
            {
                syncPhysicsObjects[i].UpdateJointAnimation();
                networkPhysicsSyncedRotations.Set(i, syncPhysicsObjects[i].transform.localRotation);
            }

            if(transform.position.y < -10f)
            {
                //Falling out of the world hurts but never eliminates on its own account
                if(playerHealth != null)
                    playerHealth.ApplyDamage(fallDamage, PlayerRef.None);

                Transform spawnPoint = SpawnPoint.PickRandom();

                if(spawnPoint != null)
                    networkRigidbody3D.Teleport(spawnPoint.position, spawnPoint.rotation);
                else
                    networkRigidbody3D.Teleport(Vector3.zero, Quaternion.identity);

                if(!IsEliminated)
                    MakeActiveRagdoll();
            }
                
        }
    }


    [Header("Footsteps")]
    [SerializeField] float footstepInterval = 0.42f;
    [SerializeField] float footstepMinSpeed = 0.15f;
    float nextFootstepTime;
    int previousFootstep;


    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    void RPC_PlayJumpLandingFeedback(bool landing, byte variation, Vector3 position)
    {
        var feedback = GetComponent<PlayerHitFeedback>();
        if (feedback == null) feedback = gameObject.AddComponent<PlayerHitFeedback>();
        feedback.PlayJump(landing, position, Object.HasInputAuthority && !IsBot);
        if (AudioManager.Instance == null) return;
        string sound = (landing ? "footstep_concrete_land_" : "foley_jump_movement_throw_") + variation.ToString("00");
        if (Object.HasInputAuthority && !IsBot) AudioManager.Instance.PlaySFX(sound);
        else AudioManager.Instance.PlaySFXAt(sound, position);
        nextFootstepTime = Time.time + 0.2f;
    }

    void UpdateFootsteps()
    {
        if (Object == null || !Object.IsValid || isKnockedDown || IsEliminated || AudioManager.Instance == null)
        {
            nextFootstepTime = 0f;
            return;
        }

        bool localPlayer = Object.HasInputAuthority && !IsBot;
        bool grounded = isGrounded;
        if (!Object.HasStateAuthority && !Object.HasInputAuthority)
        {
            grounded = false;
            int hits = Physics.SphereCastNonAlloc(transform.position, 0.1f, Vector3.down, raycastHits, 0.5f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                Collider surface = raycastHits[i].collider;
                if (surface == null || surface.transform.IsChildOf(transform) || Vector3.Dot(raycastHits[i].normal, Vector3.up) < 0.5f) continue;
                grounded = true;
                break;
            }
        }

        bool moving;
        if (localPlayer)
        {
            Vector2 input = TouchInput.Move.sqrMagnitude > 0.01f ? TouchInput.Move : moveInputVector;
            Vector3 velocity = rigidbody3D != null ? rigidbody3D.linearVelocity : Vector3.zero;
            moving = !MatchPauseMenu.IsOpen && input.sqrMagnitude >= 0.01f &&
                new Vector2(velocity.x, velocity.z).magnitude >= footstepMinSpeed && !jumpNeedsLanding;
        }
        else moving = networkedMovementSpeed >= footstepMinSpeed * 0.4f;

        if (!grounded || !moving)
        {
            nextFootstepTime = 0f;
            return;
        }

        if (Time.time < nextFootstepTime) return;
        int sound = previousFootstep == 0 ? Random.Range(1, 12) : Random.Range(1, 11);
        if (sound >= previousFootstep && previousFootstep > 0) sound++;
        previousFootstep = sound;
        string name = "footstep_concrete_" + sound;
        if (localPlayer) AudioManager.Instance.PlaySFX(name);
        else AudioManager.Instance.PlaySFXAt(name, transform.position);
        nextFootstepTime = Time.time + Mathf.Max(0.1f, footstepInterval);
    }

    public override void Render()
    {
        animator.SetFloat("movementSpeed", networkedMovementSpeed);
        UpdateFootsteps();

        bool isCarrying = playerInventory != null && playerInventory.HasHandItem && grabState != GrabState.Swinging;

        animator.SetBool("isGrabbing", isCarrying);
        animator.SetBool("isCarrying", isCarrying);

        if(!Object.HasStateAuthority)
        {
            var interpolated = new NetworkBehaviourBufferInterpolator(this);

            //Get the networked physics object from the host and updae the clients
            for(int i = 0; i < syncPhysicsObjects.Length; i++)
            {
                syncPhysicsObjects[i].transform.localRotation = Quaternion.Slerp(syncPhysicsObjects[i].transform.localRotation, networkPhysicsSyncedRotations.Get(i), interpolated.Alpha);
            }
        }

    }

    public bool CanPushChair()
    {
        return Object != null && Object.IsValid && !IsEliminated && !isKnockedDown && FindPushableChair(false) != null;
    }

    ThrowableItem FindPushableChair(bool requireAuthority)
    {
        if (rigidbody3D == null) return null;
        Vector3 origin = rigidbody3D.worldCenterOfMass;
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.01f) return null;
        int count = Physics.OverlapSphereNonAlloc(origin, pushRange, pushHits, ~0, QueryTriggerInteraction.Ignore);
        ThrowableItem best = null;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            Collider collider = pushHits[i];
            if (collider == null) continue;
            ThrowableItem item = collider.GetComponentInParent<ThrowableItem>();
            if (item == null || item.Data == null || item.Data.pushStyle != PushStyle.Wheeled || item.IsPocketed) continue;
            if (requireAuthority && !item.HasStateAuthority) continue;
            Rigidbody body = collider.attachedRigidbody;
            if (body == null || (requireAuthority && body.isKinematic)) continue;
            Vector3 delta = collider.ClosestPoint(origin) - origin;
            Vector3 flat = Vector3.ProjectOnPlane(delta, Vector3.up);
            if (flat.sqrMagnitude > 0.01f && Vector3.Dot(forward, flat.normalized) < 0.25f) continue;
            float distance = delta.sqrMagnitude;
            if (distance < bestDistance) { bestDistance = distance; best = item; }
        }
        return best;
    }

    void PushNearbyProp()
    {
        ThrowableItem chair = FindPushableChair(true);
        if (chair == null) return;
        Rigidbody target = chair.GetComponent<Rigidbody>();
        if (target == null || target.isKinematic) return;
        pushCooldown = TickTimer.CreateFromSeconds(Runner, pushCooldownSeconds);
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        chair.OnThrown(Object.InputAuthority, 0f, Object.Id);
        target.WakeUp();
        target.AddForceAtPosition(forward * pushSpeedChange * target.mass,
            target.worldCenterOfMass + Vector3.up * 0.1f, ForceMode.Impulse);
    }

    // Simple host-controlled opponents: find an item, then approach and throw
    // toward the nearest living opponent. They use the same inventory and physics.
    NetworkInputData GetBotInput()
    {
        var input = new NetworkInputData();
        if (IsEliminated || isKnockedDown || (RoundManager.Instance != null && RoundManager.Instance.State != RoundState.Playing)) return input;
        PlayerHealth opponent = null;
        float nearestOpponent = float.MaxValue;
        foreach (var candidate in PlayerHealth.All)
        {
            if (candidate == null || candidate.IsEliminated || candidate.gameObject == gameObject) continue;
            float distance = (candidate.transform.position - transform.position).sqrMagnitude;
            if (distance < nearestOpponent) { nearestOpponent = distance; opponent = candidate; }
        }
        if (opponent == null) return input;
        Vector3 towardOpponent = Vector3.ProjectOnPlane(opponent.transform.position - transform.position, Vector3.up);
        if (towardOpponent.sqrMagnitude > 0.01f)
        {
            Vector3 aim = towardOpponent.normalized;
            input.aimInput = new Vector2(aim.x, -aim.z);
        }
        if (boxingCombat != null && boxingCombat.Equipped)
        {
            Vector3 toward = Vector3.ProjectOnPlane(opponent.transform.position - transform.position, Vector3.up);
            if (toward.sqrMagnitude > 2.25f)
            {
                toward.Normalize();
                input.movementInput = new Vector2(toward.x, -toward.z);
            }
            else input.buttons.Set(InputButton.Throw, true);
            return input;
        }
        bool armed = playerInventory != null && playerInventory.HasHandItem;
        Vector3 destination = opponent.transform.position;
        if (!armed)
        {
            ThrowableItem nearest = null;
            float best = float.MaxValue;
            foreach (var item in ThrowableItem.Active)
            {
                if (item == null || item.IsPocketed || item.IsPushOnly || item.Data == null) continue;
                var itemBody = item.GetComponent<Rigidbody>();
                if (itemBody == null || itemBody.isKinematic || HandGrabHandler.IsBodyHeld(itemBody)) continue;
                float distance = (item.transform.position - transform.position).sqrMagnitude;
                if (distance < best && distance <= 144f) { best = distance; nearest = item; }
            }
            if (nearest != null)
            {
                destination = nearest.transform.position;
                if (best < 4f && Time.time >= botNextGrabTime)
                {
                    input.buttons.Set(InputButton.Grab, true);
                    botNextGrabTime = Time.time + 0.7f;
                }
            }
        }
        else
        {
            if (grabState == GrabState.None || (grabState == GrabState.Charging && throwCharge < 0.75f))
                input.buttons.Set(InputButton.Throw, true);
        }
        Vector3 direction = Vector3.ProjectOnPlane(destination - transform.position, Vector3.up);
        if (direction.sqrMagnitude > (armed ? 9f : 0.36f))
        {
            direction.Normalize();
            input.movementInput = new Vector2(direction.x, -direction.z);
        }
        return input;
    }

    public NetworkInputData GetNetworkInput()
    {
        NetworkInputData networkInputData = new NetworkInputData();
        if (MatchPauseMenu.IsOpen) { TouchInput.Reset(); return networkInputData; }

        //The on-screen stick wins when it is used, otherwise the keyboard
        networkInputData.movementInput = TouchInput.Move.sqrMagnitude > 0.01f ? TouchInput.Move : moveInputVector;

        networkInputData.aimInput = TouchInput.Aim;
        if (inputCamera == null) inputCamera = Camera.main;
        if (inputCamera != null)
        {
            Quaternion viewRotation = inputCamera.transform.rotation;
            networkInputData.movementInput = CameraRelativeInput.Movement(networkInputData.movementInput, viewRotation);
            networkInputData.aimInput = CameraRelativeInput.Aim(networkInputData.aimInput, viewRotation);
        }

        //The touch action button is Jump, and Get Up while knocked down
        bool touchAction = TouchInput.Consume(InputButton.Jump);

        //Also check the keys right now, otherwise a held key looks released when there are more ticks than frames
        networkInputData.buttons.Set(InputButton.Jump, isJumpButtonPressed || Input.GetKey(KeyCode.Space) || (touchAction && !isKnockedDown));
        networkInputData.buttons.Set(InputButton.Revive, isReviveButtonPressed || Input.GetKey(KeyCode.R) || (touchAction && isKnockedDown) || TouchInput.Consume(InputButton.Revive));
        networkInputData.buttons.Set(InputButton.Grab, isGrabButtonPressed || Input.GetKey(KeyCode.G) || TouchInput.Consume(InputButton.Grab));
        networkInputData.buttons.Set(InputButton.Throw, isThrowButtonHeld || Input.GetKey(KeyCode.F) || TouchInput.Consume(InputButton.Throw));
        networkInputData.buttons.Set(InputButton.ThrowSecond, isThrowSecondButtonHeld || Input.GetKey(KeyCode.T) || TouchInput.Consume(InputButton.ThrowSecond));
        networkInputData.buttons.Set(InputButton.ThrowLeft, TouchInput.Consume(InputButton.ThrowLeft));
        networkInputData.buttons.Set(InputButton.Push, isPushButtonPressed || Input.GetKey(KeyCode.E) || TouchInput.Consume(InputButton.Push));
        networkInputData.buttons.Set(InputButton.SwapPocket1, isSwapPocket1Pressed || Input.GetKey(KeyCode.Z) || TouchInput.Consume(InputButton.SwapPocket1));
        networkInputData.buttons.Set(InputButton.SwapPocket2, isSwapPocket2Pressed || Input.GetKey(KeyCode.X) || TouchInput.Consume(InputButton.SwapPocket2));

        isJumpButtonPressed = false;
        isPushButtonPressed = false;
        isReviveButtonPressed = false;
        isGrabButtonPressed = false;
        isThrowButtonHeld = false;
        isThrowSecondButtonHeld = false;
        isSwapPocket1Pressed = false;
        isSwapPocket2Pressed = false;

        return networkInputData;
    }

    void MakeRegdoll()
    {
        if(!Object.HasStateAuthority)
            return;

        DropHeldObject();
           
        //Update the joints rotation and send them to clients
        JointDrive jointDrive = mainJoint.slerpDrive;
        jointDrive.positionSpring = 0f;
        mainJoint.slerpDrive = jointDrive;

        for (int i = 0; i < syncPhysicsObjects.Length; i++)
        {
            syncPhysicsObjects[i].MakeRagdoll();
            
        }

        getUpTimer = TickTimer.CreateFromSeconds(Runner, minRagdollTime);

        isKnockedDown = true;
    }

    public void OnPlayerBodyPartHit()
    {
        if(!IsActiveRagdoll)
            return;

        MakeRegdoll();
    }

    void MakeActiveRagdoll()
    {
        if(!Object.HasStateAuthority)
            return;

        DropHeldObject();

        
        //Update Main Joint Drive to the original value
        JointDrive jointDrive = mainJoint.slerpDrive;
        jointDrive.positionSpring = startSlerpPositionSpring;
        mainJoint.slerpDrive = jointDrive; 

        //Update the joints rotation and send them to clients
        for (int i = 0; i < syncPhysicsObjects.Length; i++)
        {
            syncPhysicsObjects[i].MakeActiveRagdoll();
            
        }

        getUpTimer = TickTimer.None;

        isKnockedDown = false;

        if(playerHealth != null)
            playerHealth.StartInvulnerability(invulnerableAfterGetUp);
    }

    bool IsEliminated => playerHealth != null && playerHealth.IsEliminated;

    void ShortenGetUpTime(float seconds)
    {
        if(!Object.HasStateAuthority || !isKnockedDown || IsEliminated || !getUpTimer.IsRunning)
            return;

        float remaining = getUpTimer.RemainingTime(Runner) ?? 0f;

        getUpTimer = TickTimer.CreateFromSeconds(Runner, Mathf.Max(0f, remaining - seconds));
    }

    //Called by PlayerHealth on the host when health reaches zero
    public void OnEliminated()
    {
        if(!Object.HasStateAuthority)
            return;

        if(!isKnockedDown)
            MakeRegdoll();

        //Everything we carried is left behind as loot
        if(playerInventory != null)
            playerInventory.DropPockets();

        //An eliminated player never gets up
        getUpTimer = TickTimer.None;
    }

    /*void OnCollisionEnter(Collision collision)
    {
        if(collision.gameObject.CompareTag("CauseDamage"))
            MakeRegdoll();

        
    }*/

    HandGrabHandler HeldHand => handGrabHandlers[heldHandIndex];

    public bool IsChargingThrow => grabState == GrabState.Charging;

    //Host only, the aim from the last input
    Vector2 lastAimInput = Vector2.zero;

    //The button that started the current charge, the throw ends when it is released
    InputButton chargingButton = InputButton.Throw;

    void UpdateGrab(NetworkButtons buttons, NetworkButtons pressedButtons)
    {
        if(playerInventory == null)
            return;

        playerInventory.Tick();

        bool isGrabPressed = pressedButtons.IsSet(InputButton.Grab);

        switch (grabState)
        {
            case GrabState.None:
                if(isKnockedDown)
                    break;

                if(isGrabPressed)
                    playerInventory.GrabOrDrop();
                else if(pressedButtons.IsSet(InputButton.SwapPocket1))
                    playerInventory.SwapPocket(0);
                else if(pressedButtons.IsSet(InputButton.SwapPocket2))
                    playerInventory.SwapPocket(1);
                //Hand 1 is the right hand, hand 0 the left. These two only throw from their own hand
                else if(pressedButtons.IsSet(InputButton.ThrowSecond))
                    StartCharging(InputButton.ThrowSecond, playerInventory.GetThrowHand(1));
                else if(pressedButtons.IsSet(InputButton.ThrowLeft))
                    StartCharging(InputButton.ThrowLeft, playerInventory.GetThrowHand(0));
                else if(pressedButtons.IsSet(InputButton.Throw))
                {
                    //The main throw button uses the first hand that holds something
                    int hand = playerInventory.GetThrowHand(0);

                    StartCharging(InputButton.Throw, hand >= 0 ? hand : playerInventory.GetThrowHand(1));
                }
                break;

            case GrabState.Charging:
                if(!HeldHand.IsHolding || isGrabPressed)
                {
                    DropHeldObject();
                    break;
                }

                throwCharge = Mathf.Min(1f, throwCharge + Runner.DeltaTime / throwChargeTime);

                UpdateThrowAim();

                if(!buttons.IsSet(chargingButton))
                    StartThrowSwing();
                break;

            case GrabState.Swinging:
                UpdateThrowSwing(Runner.DeltaTime);
                break;
        }

        for (int i = 0; i < handGrabHandlers.Length; i++)
        {
            handGrabHandlers[i].Tick(Runner.DeltaTime);
        }
    }

    void StartCharging(InputButton button, int hand)
    {
        if(hand < 0)
            return;

        chargingButton = button;
        heldHandIndex = (byte)hand;
        heldObjectId = playerInventory.GetHandItem(hand);
        throwCharge = 0f;
        grabState = GrabState.Charging;
    }

    //Lets go of everything in the hands and gives the arms back to the ragdoll
    void DropHeldObject()
    {
        if(playerInventory != null)
            playerInventory.DropHands();

        ResetGrabState();
    }

    void ResetGrabState()
    {
        grabState = GrabState.None;
        throwCharge = 0f;
        heldObjectId = default;
        throwAim = Vector2.zero;
    }

    Vector3 GetFlatForward()
    {
        Vector3 flatForward = transform.forward;
        flatForward.y = 0f;

        return flatForward.sqrMagnitude > 0.001f ? flatForward.normalized : Vector3.forward;
    }

    //The direction of the throw on the ground, the aim while there is one, otherwise where we look
    Vector3 GetThrowDirection()
    {
        Vector2 aim = throwAim;

        return aim.sqrMagnitude > 0.01f ? new Vector3(aim.x, 0f, aim.y).normalized : GetFlatForward();
    }

    //Host only. Takes the manual aim, or turns towards the closest player in front, and turns the body that way
    void UpdateThrowAim()
    {
        Vector2 aim = Vector2.zero;
        if (lastAimInput.sqrMagnitude > 0.25f)
            aim = new Vector2(lastAimInput.x, -lastAimInput.y).normalized;

        throwAim = aim;
        if (aim == Vector2.zero || isKnockedDown) return;

        Quaternion desiredRotation = Quaternion.LookRotation(new Vector3(aim.x, 0f, aim.y), transform.up);
        mainJoint.targetRotation = Quaternion.RotateTowards(mainJoint.targetRotation, desiredRotation, Runner.DeltaTime * aimTurnSpeed);
    }

    Vector3 GetThrowVelocity(float charge)
    {
        Vector3 flatForward = GetThrowDirection();
        Vector3 right = Vector3.Cross(Vector3.up, flatForward);

        //Tilt the direction up
        Vector3 direction = Quaternion.AngleAxis(-throwPitch, right) * flatForward;

        float itemMultiplier = 1f;

        //Heavy items fly slower
        if(Runner.TryFindObject(heldObjectId, out NetworkObject heldObject) && heldObject.TryGetComponent(out ThrowableItem item) && item.Data != null)
            itemMultiplier = item.Data.throwSpeedMultiplier;

        return direction * Mathf.Lerp(minThrowSpeed, maxThrowSpeed, charge) * itemMultiplier;
    }

    //Used for the line the player sees while charging
    public int GetThrowPreview(Vector3[] points)
    {
        if(grabState != GrabState.Charging)
            return 0;

        Rigidbody heldBody = null;
        float drag = 0f;

        if(Runner.TryFindObject(heldObjectId, out NetworkObject heldObject) && heldObject.TryGetComponent(out heldBody))
            drag = heldBody.linearDamping;

        return HandGrabHandler.PredictTrajectory(HeldHand.transform.position, GetThrowVelocity(throwCharge), drag, points, transform, heldBody);
    }

    void StartThrowSwing()
    {
        HandGrabHandler hand = HeldHand;

        grabState = GrabState.Swinging;

        swingTimer = 0f;
        hasReleasedThrow = false;

        hand.SetAnchor(hand.transform.position, 0f);
        swingThrowVelocity = GetThrowVelocity(throwCharge);

        //Wind up away from the throwing direction, no matter how the arm hangs
        Vector3 armVector = hand.transform.position - hand.Arm.transform.position;
        Vector3 right = Vector3.Cross(Vector3.up, GetThrowDirection()).normalized;
        swingAxis = right;

        float forwardBefore = Vector3.Dot(armVector, GetFlatForward());
        float forwardAfter = Vector3.Dot(Quaternion.AngleAxis(windupAngle, right) * armVector, GetFlatForward());

        windupSign = forwardAfter < forwardBefore ? 1f : -1f;

        hand.Arm.BeginSwing(Mathf.Max(swingSpring, 1200f), Mathf.Max(swingDamper, 55f), swingMaxAngularVelocity);
    }


    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    void RPC_PlayThrowSound(byte itemSize, float charge)
    {
        if (AudioManager.Instance == null) return;
        string name;
        if ((ItemClass)itemSize == ItemClass.Big)
        {
            if (charge >= 0.65f && Random.Range(0, 2) == 0)
                name = Random.Range(0, 2) == 0 ? "whoosh_object_pass_large_to_left_01" : "whoosh_object_pass_large_to_right_01";
            else
                name = "whoosh_swish_high_big_" + Random.Range(1, 6).ToString("00");
        }
        else if ((ItemClass)itemSize == ItemClass.Medium)
        {
            name = charge >= 0.55f
                ? "whoosh_swish_med_fast_" + Random.Range(1, 5).ToString("00")
                : "whoosh_swish_med_" + Random.Range(1, 6).ToString("00");
        }
        else if (charge >= 0.65f)
        {
            name = Random.Range(0, 2) == 0
                ? "whoosh_swish_small_harsh_" + Random.Range(1, 6).ToString("00")
                : "whoosh_swish_high_fast_" + Random.Range(1, 5).ToString("00");
        }
        else
        {
            name = "whoosh_swish_small_" + Random.Range(1, 21).ToString("00");
        }
        if (Object.HasInputAuthority && !IsBot)
        {
            AudioManager.Instance.PlaySFX(name);
            AudioManager.Instance.Vibrate();
        }
        else AudioManager.Instance.PlaySFXAt(name, transform.position);
    }

    void UpdateThrowSwing(float deltaTime)
    {
        HandGrabHandler hand = HeldHand;
        swingTimer += deltaTime;

        float windup = Mathf.Max(windupTime, 0.24f);
        float forwardSwing = Mathf.Max(swingTime, 0.24f);
        float recovery = Mathf.Max(followThroughTime, 0.25f);
        float releaseTime = windup + forwardSwing * releasePoint;
        float backAngle = windupAngle * windupSign;
        float endAngle = -followThroughAngle * windupSign;
        float angle;
        if (swingTimer < windup)
            angle = Mathf.Lerp(0f, backAngle, Mathf.SmoothStep(0f, 1f, swingTimer / windup));
        else if (swingTimer < windup + forwardSwing)
        {
            float progress = Mathf.Clamp01((swingTimer - windup) / forwardSwing);
            angle = Mathf.Lerp(backAngle, endAngle, Mathf.SmoothStep(0f, 1f, progress));
        }
        else
            angle = Mathf.Lerp(endAngle, 0f, Mathf.SmoothStep(0f, 1f, (swingTimer - windup - forwardSwing) / recovery));

        hand.Arm.SetSwingAngle(swingAxis, angle);
        hand.SetAnchor(hand.transform.position, 0f);

        if (!hasReleasedThrow && swingTimer >= releaseTime)
        {
            hasReleasedThrow = true;
            Vector3 spin = Vector3.Cross(Vector3.up, GetFlatForward()) * -swingThrowVelocity.magnitude * 0.5f;
            Rigidbody thrownBody = hand.HeldBody;
            ThrowableItem thrownItem = thrownBody != null ? thrownBody.GetComponentInParent<ThrowableItem>() : null;
            byte size = (byte)(thrownItem != null && thrownItem.Data != null ? thrownItem.Data.itemClass : ItemClass.Small);
            bool playThrowSound = hand.IsHolding;
            hand.Throw(swingThrowVelocity, spin, throwCharge);
            if (playThrowSound) RPC_PlayThrowSound(size, throwCharge);
        }

        if (swingTimer >= windup + forwardSwing + recovery)
        {
            hand.Arm.EndSwing();
            ResetGrabState();
        }
    }

    public override void Spawned()
    {
        if(!IsBot && Object.HasInputAuthority)
        {
            Local = this;

            cinemachineVirtualCamera = FindObjectOfType<CinemachineVirtualCamera>();
            inputCamera = Camera.main;

            if (cinemachineVirtualCamera != null)
            {
                cinemachineVirtualCamera.m_Follow = transform;
                cinemachineVirtualCamera.m_LookAt = transform;
            }

            //Shows the throw line and power bar to the local player
            gameObject.AddComponent<ThrowAimUI>();

            //Lives on its own object so it keeps working after this player is removed
            new GameObject("Spectate Camera").AddComponent<SpectateCamera>();

            Utils.DebugLog("Spawned Local Player with input authority");

        }
        else
        {
            Utils.DebugLog("Spawned Remote Player without input authority");
        }

        transform.name = $"P_{Object.Id}";
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        if (Local == this) Local = null;
    }

    public void PlayerLeft(PlayerRef player)
    {
        if(Object.InputAuthority == player)
            Runner.Despawn(Object);
    }
}

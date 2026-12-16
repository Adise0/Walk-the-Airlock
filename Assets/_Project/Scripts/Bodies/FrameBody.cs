using UnityEngine;
using UnityEngine.SceneManagement;
using WTA.Ships;

namespace WTA.Bodies
{
    /// <summary>
    /// A physics body that lives in exactly one frame: the world, or a ship. It owns a separate
    /// GameObject with a Rigidbody (the owner adds the collider) and moves that object between the
    /// main scene and a ship's proxy scene as the body changes frame. The owning component
    /// (player, crate or guard) never moves its own transform for physics; that transform is for
    /// drawing only, done by <see cref="FrameBodyView"/>.
    /// Positions, rotations and velocities read and written here are in frame space: world space
    /// in the world, ship-local inside a ship (converted through the proxy's ToProxy/ToShipLocal).
    /// Plain C#, created by the owning component. Shared by players, crates and guards.
    /// Replaces the PoC's player-only CreateBody, SetFrame, SetBody and UpdateFrame.
    /// </summary>
    public sealed class FrameBody
    {
        /// <summary>
        /// The scene a world-frame body lives in (the raid scene).
        /// </summary>
        private readonly Scene _worldScene;

        /// <summary>
        /// The ship whose frame the body is in, or null in the world.
        /// </summary>
        private ShipRoot _ship;

        /// <summary>
        /// Creates the body object, in the world frame, in the given scene.
        /// </summary>
        public FrameBody(string name, Scene worldScene)
        {
            _worldScene = worldScene;
            GameObject bodyObject = new(name);
            SceneManager.MoveGameObjectToScene(bodyObject, worldScene);
            Body = bodyObject.AddComponent<Rigidbody>();
            Frame = FrameMath.World;
        }

        /// <summary>
        /// The frame the body is in: <see cref="FrameMath.World"/> or a ship id.
        /// </summary>
        public int Frame { get; private set; }

        /// <summary>
        /// The body's Rigidbody, on its own GameObject.
        /// </summary>
        public Rigidbody Body { get; }

        /// <summary>
        /// The ship whose frame the body is in, or null in the world.
        /// </summary>
        public ShipRoot Ship => _ship;

        /// <summary>
        /// The physics scene the body simulates in: the main one, or its ship's proxy. Every query
        /// about the body's surroundings goes through this.
        /// </summary>
        public PhysicsScene Scene => _ship == null ? Physics.defaultPhysicsScene : _ship.Proxy.PhysicsScene;

        /// <summary>
        /// The body's position in frame space.
        /// </summary>
        public Vector3 Position => _ship == null ? Body.position : _ship.Proxy.ToShipLocal(Body.position);

        /// <summary>
        /// The body's rotation in frame space.
        /// </summary>
        public Quaternion Rotation => _ship == null ? Body.rotation : _ship.Proxy.ToShipLocal(Body.rotation);

        /// <summary>
        /// The body's velocity in frame space.
        /// </summary>
        public Vector3 Velocity => Body.linearVelocity;

        /// <summary>
        /// Moves the body object into a frame's scene, without converting its state. An unknown
        /// ship id means the world.
        /// </summary>
        public void SetFrame(int frame)
        {
            ShipRoot ship = null;
            if (frame != FrameMath.World && !ShipRegistry.TryGet(frame, out ship))
                frame = FrameMath.World;
            if (frame == Frame)
                return;
            Frame = frame;
            _ship = ship;
            Scene target = ship == null ? _worldScene : ship.Proxy.Scene;
            SceneManager.MoveGameObjectToScene(Body.gameObject, target);
        }

        /// <summary>
        /// Sets the body's position, rotation and velocity, all in frame space, and stops its
        /// spin. Kinematic bodies keep no velocity.
        /// </summary>
        public void Place(Vector3 position, Quaternion rotation, Vector3 velocity)
        {
            Body.position = _ship == null ? position : _ship.Proxy.ToProxy(position);
            Body.rotation = _ship == null ? rotation : _ship.Proxy.ToProxy(rotation);
            if (Body.isKinematic)
                return;
            Body.linearVelocity = velocity;
            Body.angularVelocity = Vector3.zero;
        }

        /// <summary>
        /// Sets only the body's velocity, in frame space.
        /// </summary>
        public void SetVelocity(Vector3 velocity)
        {
            Body.linearVelocity = velocity;
        }

        /// <summary>
        /// Sets only the body's rotation, in frame space.
        /// </summary>
        public void SetRotation(Quaternion rotation)
        {
            Body.rotation = _ship == null ? rotation : _ship.Proxy.ToProxy(rotation);
        }

        /// <summary>
        /// What the surroundings do to a loose body moving at <paramref name="velocity"/>, as an
        /// acceleration in frame space: the ship's gravity and felt motion aboard, nothing in the
        /// world.
        /// </summary>
        public Vector3 GetSurroundingAcceleration(long tick, Vector3 velocity)
        {
            if (_ship == null || !_ship.Pose.IsReady)
                return Vector3.zero;
            Vector3 position = Position;
            return _ship.Zones.GetGravity(position, tick) + _ship.GetFeltAcceleration(tick, position, velocity);
        }

        /// <summary>
        /// Pushes a loose body with what its surroundings do to it, for the coming physics step.
        /// The server and a predicting client both use this, so they get the same result.
        /// </summary>
        public void ApplySurroundings(long tick)
        {
            Body.AddForce(GetSurroundingAcceleration(tick, Velocity), ForceMode.Acceleration);
        }

        /// <summary>
        /// The transition rule, run once at the start of each simulated tick with the poses at
        /// <paramref name="tick"/> (the previous tick, since the body's state is still that
        /// tick's result). In the world: if the body is inside a ship's zone shrunk by that ship's
        /// margin, it joins that ship. In a ship: if it is outside the zone grown by the margin,
        /// it leaves to the world. Position, rotation, velocity and spin are converted through the
        /// ship's pose. Returns true if the frame changed.
        /// If two ships qualify at once, the nearest wins, with a warning and a red line drawn to
        /// both; the path validator's gap rule should make that impossible.
        /// </summary>
        public bool UpdateFrame(long tick)
        {
            return _ship == null ? TryEnterShip(tick) : TryLeaveShip(tick);
        }

        /// <summary>
        /// Destroys the body object.
        /// </summary>
        public void Destroy()
        {
            if (Body != null)
                Object.Destroy(Body.gameObject);
        }

        /// <summary>
        /// World half of the rule: joins the nearest ship whose zone contains the body.
        /// </summary>
        private bool TryEnterShip(long tick)
        {
            Vector3 worldPosition = Body.position;
            ShipRoot best = null;
            float bestDistance = float.MaxValue;
            int qualifying = 0;
            foreach (ShipRoot ship in ShipRegistry.All)
            {
                if (!ship.Pose.IsReady)
                    continue;
                ship.Pose.GetPose(tick, out Vector3 shipPosition, out Quaternion shipRotation);
                Vector3 local = Quaternion.Inverse(shipRotation) * (worldPosition - shipPosition);
                if (!ship.Zones.IsInShipZone(local, -ship.Zones.TransitionMargin))
                    continue;
                qualifying++;
                float distance = Vector3.Distance(worldPosition, shipPosition);
                if (distance >= bestDistance)
                    continue;
                best = ship;
                bestDistance = distance;
            }
            if (best == null)
                return false;
            if (qualifying > 1)
                ReportConflict(tick, worldPosition);

            Vector3 position = worldPosition;
            Quaternion rotation = Body.rotation;
            Vector3 velocity = FrameMath.VelocityToFrame(best.ShipId, tick, worldPosition, Body.linearVelocity);
            Vector3 spin = Body.angularVelocity - ShipKinematics.AngularVelocity(best.Pose, tick);
            spin = FrameMath.RotationToFrame(best.ShipId, tick, Quaternion.identity) * spin;
            FrameMath.ToFrame(best.ShipId, tick, ref position, ref rotation);
            SetFrame(best.ShipId);
            Place(position, rotation, velocity);
            Body.angularVelocity = spin;
            return true;
        }

        /// <summary>
        /// Ship half of the rule: leaves to the world once outside the ship's grown zone.
        /// </summary>
        private bool TryLeaveShip(long tick)
        {
            Vector3 local = Position;
            if (!_ship.Pose.IsReady || _ship.Zones.IsInShipZone(local, _ship.Zones.TransitionMargin))
                return false;
            int ship = Frame;
            Vector3 position = local;
            Quaternion rotation = Rotation;
            Vector3 velocity = FrameMath.VelocityToWorld(ship, tick, local, Body.linearVelocity);
            Vector3 spin = FrameMath.RotationToWorld(ship, tick, Quaternion.identity) * Body.angularVelocity;
            spin += ShipKinematics.AngularVelocity(_ship.Pose, tick);
            FrameMath.ToWorld(ship, tick, ref position, ref rotation);
            SetFrame(FrameMath.World);
            Place(position, rotation, velocity);
            Body.angularVelocity = spin;
            return true;
        }

        /// <summary>
        /// Logs a body qualifying for two ships at once and draws a red line from it to each ship.
        /// </summary>
        private void ReportConflict(long tick, Vector3 worldPosition)
        {
            Debug.LogWarning($"{Body.name} is in two ships' zones at tick {tick}; joining the nearest. Run the path validator.", Body);
            foreach (ShipRoot ship in ShipRegistry.All)
                Debug.DrawLine(worldPosition, ship.transform.position, Color.red, 2f);
        }
    }
}

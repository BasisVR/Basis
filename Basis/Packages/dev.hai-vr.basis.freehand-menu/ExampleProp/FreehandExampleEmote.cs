using System;
using Basis;
using Basis.Network.Core;
using Basis.Scripts.BasisSdk.Players;
using Basis.Shims;
using HVR.Freehand;
using UnityEngine;

namespace HVR.Freehand.Example
{
    // The smiley of prop-freehand-example, with the motion of the Emotes prop: after a short delay it starts at the head, is thrown forward in the direction of the camera, slows down, rises slowly and fades.
    // It keeps the direction the player had when it spawned (it never turns towards the viewer) and is the right way round on both sides.
    // A plain class owned by FreehandExample (which creates it, forwards the menu listener and the network messages to it).
    //
    // It is one ParticleSystem (the "Emote" object of the prefab) that this class only emits particles into; the motion is made by its modules, set in the prefab:
    // world space, mesh renderer (a quad) with a transparent material, 3D start rotation, Limit Velocity Over Lifetime with a drag of 4 (the momentum of the throw decays with a time constant of 0.25 s),
    // an upward gravity (the slow rise), Size Over Lifetime (the pop) and Color Over Lifetime (the fade in and out). Each smiley is two particles back to back, so it reads right from both sides.
    [Cilboxable]
    public class FreehandExampleEmote
    {
        private const float Delay = 0.15f;
        private const float Life = 3.5f;
        private const float Distance = 1.1f;        // where the emoji ends up, metres from the head along the look direction (times the avatar scale)
        private const float StartOffset = 0.12f;    // it starts this close to the head (times the avatar scale)
        private const float ThrowTau = 0.25f;       // the forward momentum decays with this time constant (seconds); the prefab's drag is 1 / ThrowTau
        private const float Size = 0.32f;
        private const float RecoverSeconds = 4f;
        private const int MaxLevel = 5;
        private const byte MsgSpawn = 1;

        // given by FreehandExample
        public BasisNetworkShim network;
        public byte NetReady;

        private ParticleSystem _particles;
        private int _level;
        private float _lastAccepted = -1000f;
        private byte _pending;
        private float _pendAt;

        // root is the prop's root, "Emote" is a child of it
        public void Init(Transform root)
        {
            Transform emoteTransform = root.Find("Emote");
            if (emoteTransform != null) _particles = emoteTransform.GetComponent<ParticleSystem>();
        }

        // Right: the smiley. A custom icon: the item is a picture without text; the menu asks for the picture named "smile" (FreehandExample answers). FreehandExample also gives the OnPress listener.
        public FreehandItem CreateItem(Action<FreehandInteractionEvent> onPress)
        {
            return new FreehandItem("smile", "item.smile", onPress)
            {
                List = FreehandItemList.Right,
                CustomIcon = "smile"
            };
        }

        private float GapForLevel(int level)
        {
            float gap = 0.5f;
            for (int i = 1; i < level; i++) gap *= 2f;
            return gap;
        }

        // The smiley item was pressed.
        // Debounce (circuit breaker): after a smiley, the next one is accepted 0.5 s later, then 1 s, 2 s, 4 s ...; the level cools down every 4 s of quiet.
        public void Request()
        {
            float now = Time.time;
            float quiet = now - _lastAccepted;
            int level = _level - (int)(quiet / RecoverSeconds);
            if (level < 0) level = 0;
            if (level > 0 && quiet < GapForLevel(level)) return;
            if (_pending == 1) return;
            _level = level + 1;
            if (_level > MaxLevel) _level = MaxLevel;
            _lastAccepted = now;
            _pending = 1;
            _pendAt = now + Delay;
        }

        // every frame
        public void Update()
        {
            if (_pending == 1 && Time.time >= _pendAt) SpawnPending();
        }

        // Two particles, back to back. The velocity is the throw: it decays with the drag of the prefab (v0 = distance / tau gives about "distance" in total).
        private void Spawn(Vector3 pos, float yaw, Vector3 dir, float scale)
        {
            if (_particles == null) return;
            Vector3 velocity = dir * ((Distance - StartOffset) * scale / ThrowTau);
            for (int side = 0; side < 2; side++)
            {
                ParticleSystem.EmitParams emitParams = new ParticleSystem.EmitParams();
                emitParams.position = pos;
                emitParams.velocity = velocity;
                emitParams.startSize = Size * scale;
                emitParams.startLifetime = Life;
                emitParams.rotation3D = new Vector3(0f, yaw + 180f * side, 0f);
                _particles.Emit(emitParams, 1);
            }
        }

        private void SpawnPending()
        {
            _pending = 0;
            Camera cam = Camera.main;
            if (cam == null) return;
            float scale = 1f;
            IBasisPlayer player = BasisPlayersShim.Local;
            if (player != null)
            {
                float avatarScale = BasisPlayersShim.GetAvatarScale(player);
                if (avatarScale > 0.05f) scale = avatarScale;
            }
            if (scale > 10f) scale = 10f;
            Vector3 forward = cam.transform.forward;
            // starts at the avatar's head, thrown forward from there
            Vector3 head = Vector3.zero;
            if (player != null) head = player.GetBonePosition(HumanBodyBones.Head);
            if (head.sqrMagnitude < 0.0001f) head = cam.transform.position;
            Vector3 pos = head + forward * (StartOffset * scale);
            // the direction of the player on the ground plane, fixed from now on (the picture never turns towards the viewer)
            Vector3 flat = new Vector3(Vector3.Dot(forward, Vector3.right), 0f, Vector3.Dot(forward, Vector3.forward));
            if (flat.sqrMagnitude < 0.01f)
            {
                Vector3 up = cam.transform.up;
                flat = new Vector3(Vector3.Dot(up, Vector3.right), 0f, Vector3.Dot(up, Vector3.forward));
                if (Vector3.Dot(forward, Vector3.up) > 0f) flat = -flat;
                if (flat.sqrMagnitude < 0.0001f) flat = Vector3.forward;
            }
            float yaw = Quaternion.LookRotation(flat.normalized, Vector3.up).eulerAngles.y;
            Spawn(pos, yaw, forward, scale);
            if (network != null && NetReady == 1)
            {
                byte[] packet = new byte[1 + 12 + 4 + 4 + 12];
                packet[0] = MsgSpawn;
                BasisBinaryShim.WriteVector3(packet, 1, pos);
                BasisBinaryShim.WriteSingle(packet, 13, yaw);
                BasisBinaryShim.WriteSingle(packet, 17, scale);
                BasisBinaryShim.WriteVector3(packet, 21, forward);
                network.SendCustomNetworkEvent(packet, DeliveryMethod.ReliableOrdered);
            }
        }

        // A network message arrived; true when it was a smiley.
        public bool HandleNetMessage(byte[] packet)
        {
            if (packet[0] != MsgSpawn) return false;
            if (packet.Length >= 33)
            {
                float scale = BasisBinaryShim.ReadSingle(packet, 17);
                if (!(scale > 0.05f && scale < 10.5f)) scale = 1f;
                Spawn(BasisBinaryShim.ReadVector3(packet, 1), BasisBinaryShim.ReadSingle(packet, 13), BasisBinaryShim.ReadVector3(packet, 21), scale);
            }
            return true;
        }
    }
}

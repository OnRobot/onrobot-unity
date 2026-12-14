using System;
using System.Collections;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OnRobot.Grippers;
using UnityEngine;
using UnityEngine.TestTools;

namespace OnRobot.Tests
{
    /// <summary>OnRobotGripper component in Play mode, simulated and against the mock Compute Box.</summary>
    public class OnRobotGripperTests
    {
        GameObject m_GameObject;
        MockModbusServer m_Server;

        [TearDown]
        public void TearDown()
        {
            if (m_GameObject != null)
                UnityEngine.Object.Destroy(m_GameObject);
            m_Server?.Dispose();
            m_Server = null;
        }

        OnRobotGripper CreateGripper(GripperMode mode)
        {
            m_GameObject = new GameObject("Gripper");
            m_GameObject.SetActive(false);
            var gripper = m_GameObject.AddComponent<OnRobotGripper>();
            gripper.Mode = mode;
            return gripper;
        }

        static IEnumerator WaitUntil(Func<bool> condition, float timeoutSeconds, string what)
        {
            var deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > deadline)
                    Assert.Fail($"timed out waiting for {what}");
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator Simulated_CloseAndOpen_ReachTargets()
        {
            var gripper = CreateGripper(GripperMode.Simulated);
            m_GameObject.SetActive(true);

            Assert.That(gripper.IsReady, Is.True);
            Assert.That(gripper.ConnectionState, Is.EqualTo(GripperConnectionState.Simulated));
            Assert.That(gripper.WidthMm, Is.EqualTo(160.0), "the default RG6 starts fully open");

            var finished = 0;
            gripper.MotionFinished += (g, r) => finished++;

            Assert.That(gripper.Close(), Is.True);
            yield return WaitUntil(() => finished == 1, 5f, "close");
            Assert.That(gripper.Status.LastMotion, Is.EqualTo(GripperMotionResult.Reached));
            Assert.That(gripper.WidthMm, Is.EqualTo(0.0).Within(1e-6));

            Assert.That(gripper.MoveTo(80.0, 30.0), Is.True);
            yield return WaitUntil(() => finished == 2, 5f, "move");
            Assert.That(gripper.WidthMm, Is.EqualTo(80.0).Within(1e-6));
            Assert.That(gripper.Status.TargetForceN, Is.EqualTo(30.0));
        }

        [UnityTest]
        public IEnumerator Simulated_CloseOnObject_Grips()
        {
            var gripper = CreateGripper(GripperMode.Simulated);
            m_GameObject.SetActive(true);
            gripper.SimulatedObjectWidthMm = 60.0;

            gripper.Close();
            yield return WaitUntil(() => gripper.Status.LastMotion == GripperMotionResult.Gripped, 5f, "grip");
            Assert.That(gripper.GripDetected, Is.True);
            Assert.That(gripper.WidthMm, Is.EqualTo(60.0).Within(1e-6));
        }

        [UnityTest]
        public IEnumerator Simulated_ClampsWidthAndForce()
        {
            var gripper = CreateGripper(GripperMode.Simulated);
            m_GameObject.SetActive(true);

            LogAssert.Expect(LogType.Warning, new Regex("width 500.0 mm clamped to 160.0 mm"));
            LogAssert.Expect(LogType.Warning, new Regex("force 999 N clamped to 120 N"));
            Assert.That(gripper.MoveTo(500.0, 999.0), Is.True);
            yield return null;
            Assert.That(gripper.Status.TargetWidthMm, Is.EqualTo(160.0));
            Assert.That(gripper.Status.TargetForceN, Is.EqualTo(120.0));
        }

        [UnityTest]
        public IEnumerator Live_RefusesCommandsUntilConnected_ThenMirrorsHardware()
        {
            m_Server = new MockModbusServer { WidthMm = 70.0 };
            var gripper = CreateGripper(GripperMode.Live);
            gripper.Connection.Host = "127.0.0.1";
            gripper.Connection.Port = m_Server.Port;
            gripper.Connection.TimeoutMilliseconds = 300;

            m_GameObject.SetActive(true);
            LogAssert.Expect(LogType.Warning, new Regex("Close refused: gripper is Connecting"));
            Assert.That(gripper.Close(), Is.False, "commands are refused before the link is up");

            yield return WaitUntil(() => gripper.ConnectionState == GripperConnectionState.Connected && gripper.Status.HasWidth, 5f, "connected");
            Assert.That(gripper.WidthMm, Is.EqualTo(70.0).Within(0.05));
            Assert.That(m_Server.Writes, Is.Empty);

            Assert.That(gripper.MoveTo(20.0), Is.True);
            yield return WaitUntil(() => gripper.Status.LastMotion == GripperMotionResult.Reached, 5f, "reached");
            Assert.That(gripper.WidthMm, Is.EqualTo(20.0).Within(0.05));
        }

        [UnityTest]
        public IEnumerator LiveBackendFactory_ReplacesModbusBackend()
        {
            SimulatedGripperBackend custom = null;
            var gripper = CreateGripper(GripperMode.Live);
            gripper.LiveBackendFactory = g => custom = new SimulatedGripperBackend(100, 1000, 50);
            m_GameObject.SetActive(true);

            Assert.That(custom, Is.Not.Null, "the factory is used in Live mode");
            Assert.That(gripper.MoveTo(20.0), Is.True);
            yield return WaitUntil(() => gripper.Status.LastMotion == GripperMotionResult.Reached, 5f, "reached");
            Assert.That(gripper.WidthMm, Is.EqualTo(20.0).Within(1e-6));
        }

        [UnityTest]
        public IEnumerator SwitchingMode_RestartsBackend()
        {
            m_Server = new MockModbusServer { WidthMm = 42.0 };
            var gripper = CreateGripper(GripperMode.Simulated);
            gripper.Connection.Host = "127.0.0.1";
            gripper.Connection.Port = m_Server.Port;
            m_GameObject.SetActive(true);
            Assert.That(gripper.ConnectionState, Is.EqualTo(GripperConnectionState.Simulated));

            gripper.Mode = GripperMode.Live;
            yield return WaitUntil(() => gripper.ConnectionState == GripperConnectionState.Connected && gripper.Status.HasWidth, 5f, "connected");
            Assert.That(gripper.WidthMm, Is.EqualTo(42.0).Within(0.05));

            gripper.Mode = GripperMode.Simulated;
            yield return null;
            Assert.That(gripper.ConnectionState, Is.EqualTo(GripperConnectionState.Simulated));
        }
    }
}

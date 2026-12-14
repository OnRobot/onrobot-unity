using NUnit.Framework;
using OnRobot.Grippers;

namespace OnRobot.Tests
{
    /// <summary>Simulated backend: motion, grip and stop, stepped deterministically.</summary>
    public class SimulatedGripperBackendTests
    {
        static GripperStatus Run(SimulatedGripperBackend sim, double seconds, double step = 0.02)
        {
            for (var t = 0.0; t < seconds; t += step)
                sim.Tick(step);
            sim.TryGetStatus(out var status);
            return status;
        }

        [Test]
        public void MovesAtConfiguredSpeedAndReachesTarget()
        {
            var sim = new SimulatedGripperBackend(160, 100, 160);
            sim.Start();
            sim.Submit(GripperCommand.Move(60, 20));

            var halfway = Run(sim, 0.5);
            Assert.That(halfway.IsBusy, Is.True);
            Assert.That(halfway.WidthMm, Is.EqualTo(110).Within(1.0));
            Assert.That(halfway.LastMotion, Is.EqualTo(GripperMotionResult.InProgress));

            var done = Run(sim, 1.0);
            Assert.That(done.IsBusy, Is.False);
            Assert.That(done.WidthMm, Is.EqualTo(60).Within(1e-9));
            Assert.That(done.LastMotion, Is.EqualTo(GripperMotionResult.Reached));
            Assert.That(done.FinishedMotions, Is.EqualTo(1));
        }

        [Test]
        public void ClosingOntoObject_StopsWithGrip_AndOpeningReleases()
        {
            var sim = new SimulatedGripperBackend(160, 200, 160) { ObjectWidthMm = 45 };
            sim.Start();
            sim.Submit(GripperCommand.Move(0, 40));
            var gripped = Run(sim, 2.0);
            Assert.That(gripped.LastMotion, Is.EqualTo(GripperMotionResult.Gripped));
            Assert.That(gripped.GripDetected, Is.True);
            Assert.That(gripped.WidthMm, Is.EqualTo(45).Within(1e-9));

            sim.Submit(GripperCommand.Move(160, 40));
            var open = Run(sim, 2.0);
            Assert.That(open.GripDetected, Is.False);
            Assert.That(open.WidthMm, Is.EqualTo(160).Within(1e-9));
        }

        [Test]
        public void ObjectWiderThanFingers_IsIgnored()
        {
            var sim = new SimulatedGripperBackend(160, 200, 50) { ObjectWidthMm = 80 };
            sim.Start();
            sim.Submit(GripperCommand.Move(0, 40));
            Assert.That(Run(sim, 1.0).LastMotion, Is.EqualTo(GripperMotionResult.Reached));
        }

        [Test]
        public void Stop_HaltsMotion()
        {
            var sim = new SimulatedGripperBackend(160, 100, 160);
            sim.Start();
            sim.Submit(GripperCommand.Move(0, 20));
            var moving = Run(sim, 0.3);
            sim.Submit(GripperCommand.Stop());
            var stopped = Run(sim, 1.0);
            Assert.That(stopped.IsBusy, Is.False);
            Assert.That(stopped.LastMotion, Is.EqualTo(GripperMotionResult.Stopped));
            Assert.That(stopped.WidthMm, Is.EqualTo(moving.WidthMm).Within(1e-9));
        }

        [Test]
        public void TargetIsClampedToRange()
        {
            var sim = new SimulatedGripperBackend(110, 500, 50);
            sim.Start();
            sim.Submit(GripperCommand.Move(500, 20));
            Assert.That(Run(sim, 1.0).WidthMm, Is.EqualTo(110).Within(1e-9));
        }

        [Test]
        public void TryGetStatus_ReportsChangesOnce()
        {
            var sim = new SimulatedGripperBackend(160, 100, 160);
            sim.Start();
            Assert.That(sim.TryGetStatus(out _), Is.True);
            Assert.That(sim.TryGetStatus(out _), Is.False);
            sim.Tick(0.1);
            Assert.That(sim.TryGetStatus(out _), Is.False, "idle ticks are not changes");
        }
    }
}

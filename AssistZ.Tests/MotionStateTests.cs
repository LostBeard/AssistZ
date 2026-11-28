using AssistZ.Video;
using Xunit;

namespace AssistZ.Tests
{
    public class MotionStateTests
    {
        static readonly DateTime T0 = new(2026, 11, 28, 6, 18, 0, DateTimeKind.Utc);

        static MotionState Fed(float score, int frames = 30)
        {
            var m = new MotionState();
            for (int i = 0; i < frames; i++) m.Add(T0.AddSeconds(i / 30.0), score);
            return m;
        }

        [Fact]
        public void Walking_IsMoving_StandingIsNot()
        {
            Assert.True(Fed(1 - 0.04f).IsMoving(T0.AddSeconds(0.9)));     // the live walking median
            Assert.False(Fed(1 - 0.005f).IsMoving(T0.AddSeconds(0.9)));   // the live standing median
            Assert.Null(new MotionState().IsMoving(T0));                   // no video: unknown, not still
            Assert.Null(Fed(0.96f).IsMoving(T0.AddSeconds(5)));            // nothing in the last half second
        }

        [Fact]
        public void OneJerk_IsNotWalking()
        {
            var m = Fed(1 - 0.003f);
            m.Add(T0.AddSeconds(1.0), 0.5f);    // a single big change: the median holds
            Assert.False(m.IsMoving(T0.AddSeconds(1.0)));
        }

        [Fact]
        public void Kick_IsAVerticalJumpAroundTheShot()
        {
            var m = new MotionState();
            for (int i = 0; i < 30; i++) m.Add(T0.AddSeconds(i / 30.0), 0.999f, 0);
            Assert.False(m.Kicked(T0.AddSeconds(0.5)));                  // enemy shot while aiming: the view stays put
            m.Add(T0.AddSeconds(1.2), 0.99f, -7);                        // own shot: a 7 px kick
            Assert.True(m.Kicked(T0.AddSeconds(0.9)));                   // 0.3 s after the sound: inside the window
            Assert.False(m.Kicked(T0.AddSeconds(0.5)));                  // 0.7 s before it: outside
            Assert.Null(new MotionState().Kicked(T0));                   // no video
        }

        [Fact]
        public void OwnSteps_NeedsAllFourAndMovement()
        {
            Assert.True(MotionState.OwnSteps("gunshot", "footsteps", 0.2f, 2, true, 10));
            Assert.False(MotionState.OwnSteps("gunshot", "footsteps", 0.2f, 2, false, 10));   // standing: rain-covered gunfire looks like this
            Assert.False(MotionState.OwnSteps("gunshot", "footsteps", 0.2f, 2, null, 10));    // no video: no change
            Assert.False(MotionState.OwnSteps("gunshot", "footsteps", 0.5f, 2, true, 10));    // a sure probe
            Assert.False(MotionState.OwnSteps("gunshot", "gunshot", 0.2f, 2, true, 10));      // CLAP hears a shot
            Assert.False(MotionState.OwnSteps("gunshot", "footsteps", 0.2f, 12, true, 10));   // from the side
            Assert.False(MotionState.OwnSteps("infected attack", "footsteps", 0.2f, 2, true, 10));
        }
    }
}

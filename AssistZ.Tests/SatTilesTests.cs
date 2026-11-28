using AssistZ.Map;
using Xunit;

namespace AssistZ.Tests
{
    public class SatTilesTests
    {
        static readonly SatTiles Cher = new("maps/chernarusplus/sat", 15360, 6);   // top level 8192 px: 1.875 m per px

        [Fact]
        public void Level_FollowsTheZoom()
        {
            Assert.Equal(2, Cher.LevelFor(15360));      // whole map on 800 px: 19.2 m per screen px; level 2 is 15 m per px
            Assert.Equal(5, Cher.LevelFor(1000));       // 1.25 m per screen px: finer than the top level, so the top level
            Assert.Equal(0, Cher.LevelFor(100000));
        }

        [Fact]
        public void Visible_OnlyTheTilesInView()
        {
            Assert.Equal(16, Cher.Visible(2, 7680, 7680, 15360).Count());                  // all of level 2
            var t = Cher.Visible(5, 240, 15360 - 240, 400).ToList();                       // 400 m in the north-west corner: 480 m tiles
            Assert.Equal(new[] { (0, 0) }, t);
            Assert.Equal(4, Cher.Visible(5, 480, 15360 - 480, 400).Count());               // on a corner of four tiles
            Assert.Equal("maps/chernarusplus/sat/5/0_0.jpg", Cher.Url(5, 0, 0));
        }
    }
}

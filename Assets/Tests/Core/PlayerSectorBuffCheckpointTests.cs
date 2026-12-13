using NUnit.Framework;
using TheBond.Player;

namespace TheBond.Tests.Core
{
    /// <summary>Sector buff checkpoint: snapshot on sector entry, roll back on death in that sector.</summary>
    public class PlayerSectorBuffCheckpointTests
    {
        private int changedCount;

        private void OnChanged() => changedCount++;

        [SetUp]
        public void SetUp()
        {
            PlayerUpgradeRun.Reset();
            changedCount = 0;
            PlayerUpgradeRun.Changed += OnChanged;
        }

        [TearDown]
        public void TearDown()
        {
            PlayerUpgradeRun.Changed -= OnChanged;
            PlayerUpgradeRun.Reset();
        }

        private static void GiveSector1Buffs()
        {
            PlayerUpgradeRun.Add(PlayerStatusPresets.RicochetRounds); // Lv.1
            PlayerUpgradeRun.Add(PlayerStatusPresets.PhaseDash);
            PlayerUpgradeRun.Add(PlayerStatusPresets.PhaseDash);      // Lv.2
        }

        private static void AssertSector1Buffs()
        {
            Assert.AreEqual(2, PlayerUpgradeRun.Count);
            Assert.AreEqual(PlayerUpgradeRun.RicochetRounds, PlayerUpgradeRun.Upgrades[0].Id);
            Assert.AreEqual(PlayerUpgradeRun.PhaseDash, PlayerUpgradeRun.Upgrades[1].Id);
            Assert.AreEqual(1, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.RicochetRounds));
            Assert.AreEqual(2, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.PhaseDash));
            Assert.IsFalse(PlayerUpgradeRun.Contains(PlayerUpgradeRun.FrostRounds));
            Assert.AreEqual(0, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.FrostRounds));
        }

        [Test]
        public void Restore_WithoutCheckpoint_DoesNothing()
        {
            Assert.IsFalse(PlayerUpgradeRun.HasSectorCheckpoint);
            PlayerUpgradeRun.Add(PlayerStatusPresets.RicochetRounds);
            changedCount = 0;
            PlayerUpgradeRun.RestoreSectorCheckpoint();
            Assert.AreEqual(1, PlayerUpgradeRun.Count);
            Assert.AreEqual(1, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.RicochetRounds));
            Assert.AreEqual(0, changedCount);
            Assert.IsFalse(PlayerUpgradeRun.HasSectorCheckpoint);
        }

        [Test]
        public void Sector1EmptyCheckpoint_PickTwoBuffs_RestoreBackToEmpty()
        {
            PlayerUpgradeRun.SaveSectorCheckpoint();
            Assert.IsTrue(PlayerUpgradeRun.HasSectorCheckpoint);

            PlayerUpgradeRun.Add(PlayerStatusPresets.RicochetRounds);
            PlayerUpgradeRun.Add(PlayerStatusPresets.FrostRounds);
            Assert.AreEqual(2, PlayerUpgradeRun.Count);

            changedCount = 0;
            PlayerUpgradeRun.RestoreSectorCheckpoint();
            Assert.AreEqual(0, PlayerUpgradeRun.Count);
            Assert.AreEqual(0, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.RicochetRounds));
            Assert.AreEqual(0, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.FrostRounds));
            Assert.AreEqual(1, changedCount, "Changed fires when the restore removes buffs");
            Assert.IsTrue(PlayerUpgradeRun.HasSectorCheckpoint, "checkpoint is kept after restore");
        }

        [Test]
        public void Sector2Checkpoint_RemovesNewBuffs_RevertsLevelUps_KeepsCarriedBuffs()
        {
            GiveSector1Buffs();
            PlayerUpgradeRun.SaveSectorCheckpoint(); // Sector 2 entry

            PlayerUpgradeRun.Add(PlayerStatusPresets.FrostRounds);     // new: Lv.1
            PlayerUpgradeRun.Add(PlayerStatusPresets.RicochetRounds);  // Lv.1 -> Lv.2
            Assert.AreEqual(3, PlayerUpgradeRun.Count);
            Assert.AreEqual(2, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.RicochetRounds));
            Assert.AreEqual(1, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.FrostRounds));

            changedCount = 0;
            PlayerUpgradeRun.RestoreSectorCheckpoint();
            AssertSector1Buffs();
            Assert.AreEqual(1, changedCount, "Changed fires once on a restore that changed the state");
        }

        [Test]
        public void RestoreTwice_SameSector_PreservesSector1BuffsIdentically()
        {
            GiveSector1Buffs();
            PlayerUpgradeRun.SaveSectorCheckpoint();

            // First death.
            PlayerUpgradeRun.Add(PlayerStatusPresets.FrostRounds);
            PlayerUpgradeRun.SetLevel(PlayerUpgradeRun.PhaseDash, PlayerUpgradeRun.MaxLevel);
            PlayerUpgradeRun.RestoreSectorCheckpoint();
            AssertSector1Buffs();

            // Retry the sector, level up again, die again.
            PlayerUpgradeRun.Add(PlayerStatusPresets.RicochetRounds);
            PlayerUpgradeRun.Remove(PlayerUpgradeRun.PhaseDash);
            changedCount = 0;
            PlayerUpgradeRun.RestoreSectorCheckpoint();
            AssertSector1Buffs();
            Assert.AreEqual(1, changedCount);

            // Dying again straight away changes nothing, so Changed stays quiet.
            changedCount = 0;
            PlayerUpgradeRun.RestoreSectorCheckpoint();
            AssertSector1Buffs();
            Assert.AreEqual(0, changedCount, "no Changed when the state already matches the checkpoint");
            Assert.IsTrue(PlayerUpgradeRun.HasSectorCheckpoint);
        }

        [Test]
        public void Checkpoint_IsDeepCopy_NotAffectedByLaterChanges()
        {
            GiveSector1Buffs();
            PlayerUpgradeRun.SaveSectorCheckpoint();
            PlayerUpgradeRun.Reset(); // also clears the checkpoint
            Assert.IsFalse(PlayerUpgradeRun.HasSectorCheckpoint);

            GiveSector1Buffs();
            PlayerUpgradeRun.SaveSectorCheckpoint();
            PlayerUpgradeRun.Remove(PlayerUpgradeRun.RicochetRounds);
            PlayerUpgradeRun.SetLevel(PlayerUpgradeRun.PhaseDash, 3);
            PlayerUpgradeRun.RestoreSectorCheckpoint();
            AssertSector1Buffs();
        }

        [Test]
        public void Reset_ClearsUpgradesAndCheckpoint()
        {
            GiveSector1Buffs();
            PlayerUpgradeRun.SaveSectorCheckpoint();
            Assert.IsTrue(PlayerUpgradeRun.HasSectorCheckpoint);

            PlayerUpgradeRun.Reset();
            Assert.AreEqual(0, PlayerUpgradeRun.Count);
            Assert.IsFalse(PlayerUpgradeRun.HasSectorCheckpoint);

            // A restore after Reset must not bring the old buffs back.
            PlayerUpgradeRun.RestoreSectorCheckpoint();
            Assert.AreEqual(0, PlayerUpgradeRun.Count);
        }
    }
}

namespace helengine.painting.tests {
    /// <summary>Verifies event-distance and byte admission independently from I/O worker concurrency.</summary>
    public sealed class PaintStoreAdmissionTests {
        /// <summary>A delayed first event pins all 32 slots even when every later physical write finishes.</summary>
        [Fact] public void LateFirstEventPinsWindowOf32() {
            using var window = new PaintStoreAdmissionWindow(new PaintStoreWriterOptions(32, 65536, 1024, 4096), 0);
            for (int i = 1; i <= 32; i++) { Assert.True(window.TryReserve(Id(i), 256, out long sequence)); Assert.Equal(i, sequence); }
            for (int i = 2; i <= 32; i++) window.MarkWritten(i);
            Assert.False(window.TryReserve(Id(33), 256, out long rejected)); Assert.Equal(0, rejected);
            Assert.Throws<InvalidOperationException>(() => window.ConfirmDurable(2));
            Assert.Equal(32, window.Count); Assert.Equal(12288, window.ReservedBytes);
            window.MarkWritten(1); window.ConfirmDurable(1);
            Assert.True(window.TryReserve(Id(33), 256, out long next)); Assert.Equal(33, next);
        }
        /// <summary>Small byte capacity stops admission before the independent event count limit.</summary>
        [Fact] public void BytesSaturateIndependentlyAndControlReserveIsNeverSpent() {
            using var window = new PaintStoreAdmissionWindow(new PaintStoreWriterOptions(32, 4096, 1024, 2048), 0);
            Assert.True(window.TryReserve(Id(1), 2048, out long first));
            Assert.False(window.TryReserve(Id(2), 1, out long rejected));
            Assert.Equal(1, window.Count); Assert.Equal(4096, window.ReservedBytes);
            window.MarkWritten(first); window.ConfirmDurable(first);
            Assert.Equal(2048, window.ReservedBytes); Assert.True(window.TryReserve(Id(2), 2048, out long second)); Assert.Equal(2, second);
        }
        /// <summary>A definitive predecessor problem preserves later reservations and their completed writes.</summary>
        [Fact] public void BlockPreservesDependentsWithoutRebaseOrNewAdmissions() {
            using var window = new PaintStoreAdmissionWindow(new PaintStoreWriterOptions(4, 8192, 1024, 2048), 0);
            window.TryReserve(Id(1), 512, out long first); window.TryReserve(Id(2), 512, out long second);
            window.MarkWritten(second); window.Block(first);
            Assert.Equal(first, window.BlockedSequence); Assert.Equal(2, window.Count); Assert.Equal(3072, window.ReservedBytes);
            Assert.False(window.TryReserve(Id(3), 1, out long refused));
            window.MarkWritten(first);
            Assert.Throws<InvalidOperationException>(() => window.ConfirmDurable(first));
            window.ResolveBlock(first); window.ConfirmDurable(first); window.ConfirmDurable(second);
            Assert.Equal(2, window.LastDurableSequence); Assert.Equal(0, window.Count);
        }
        /// <summary>Rejected admission cannot consume a logical number; confirmed slots are reused safely.</summary>
        [Fact] public void RingReuseDoesNotReuseLogicalIdentities() {
            using var window = new PaintStoreAdmissionWindow(new PaintStoreWriterOptions(2, 8192, 1024, 2048), 70);
            for (int i = 71; i <= 171; i++) {
                Assert.True(window.TryReserve(Id(i), 128, out long sequence)); Assert.Equal(i, sequence);
                window.MarkWritten(sequence); window.ConfirmDurable(sequence);
                Assert.Throws<InvalidOperationException>(() => window.MarkWritten(sequence));
            }
            Assert.Equal(171, window.LastDurableSequence);
        }
        /// <summary>The same pending transaction cannot be admitted twice or replace an accepted reservation.</summary>
        [Fact] public void DuplicatePendingIdentityAndImpossibleReservationFail() {
            using var window = new PaintStoreAdmissionWindow(new PaintStoreWriterOptions(4, 4096, 1024, 2048), 0);
            window.TryReserve(Id(1), 100, out long first);
            Assert.Throws<InvalidOperationException>(() => window.TryReserve(Id(1), 100, out long duplicate));
            Assert.Throws<ArgumentOutOfRangeException>(() => window.TryReserve(Id(2), 2049, out long tooLarge));
            Assert.Equal(1, window.Count);
        }
        /// <summary>A canonical test identity independent of production ID generation.</summary>
        static string Id(int value) { return value.ToString("x32"); }
    }
}

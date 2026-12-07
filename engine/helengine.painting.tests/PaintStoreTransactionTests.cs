namespace helengine.painting.tests {
    /// <summary>Exercises transaction boundaries against fault-injected bytes, rather than mocking confirmation.</summary>
    public sealed class PaintStoreTransactionTests {
        /// <summary>Independent canonical identities for test events and framing objects.</summary>
        static string Id(int value) { return value.ToString("x32"); }
        /// <summary>Small explicit writer policies; 32 events do not allocate 32 workers.</summary>
        static PaintStoreWriterOptions Options(int events = 32) { return new PaintStoreWriterOptions(events, 262144, 1024, 16384); }
        /// <summary>Drives bounded recovery over actual framed bytes.</summary>
        static PaintStoreRecovery Recover(MemoryPaintStoreIo io) {
            var recovery = new PaintStoreRecovery(io, 1024);
            for (int i = 0; i < 1000000 && !recovery.IsComplete; i++) recovery.Advance();
            Assert.True(recovery.IsComplete); return recovery;
        }
        /// <summary>Drives the real coordinator to a durable result or an explicit blocking failure.</summary>
        static void Drain(PaintStoreWriter writer) {
            for (int i = 0; i < 1000000 && writer.PendingCount != 0 && !writer.HasFailure; i++) writer.Advance();
            Assert.True(writer.PendingCount == 0 || writer.HasFailure);
        }
        /// <summary>Adds one independent event after reservation; resource records are included in the same transaction.</summary>
        static long Begin(PaintStoreWriter writer, int number, string[] dependencies) {
            Assert.True(writer.TryBegin(Id(number * 10), Id(number * 10 + 1), Id(number * 10 + 2), 4096, out long sequence));
            writer.AddRecord(sequence, PaintStoreRecordKind.Edit, Id(number * 10 + 3), dependencies, new byte[] {(byte)number});
            return sequence;
        }
        /// <summary>The coordinator may write 2 before 1, but recovery exposes an ordered confirmation chain.</summary>
        [Fact] public void ReorderedPhysicalEventsRecoverLogicalOrder() {
            using var io = new MemoryPaintStoreIo(Id(999)); using var initial = Recover(io);
            using var writer = new PaintStoreWriter(io, Options(), initial);
            long first = Begin(writer, 1, Array.Empty<string>()), second = Begin(writer, 2, new[] {Id(13)});
            writer.Seal(second);
            for (int i = 0; i < 20; i++) writer.Advance();
            Assert.Equal(0, writer.LastConfirmedSequence); Assert.True(io.Length > 64);
            writer.Seal(first); Drain(writer);
            Assert.False(writer.HasFailure); Assert.Equal(2, writer.LastConfirmedSequence);
            using var recovered = Recover(io); Assert.False(recovered.HasFailure); Assert.Equal(2, recovered.LastConfirmedSequence);
            Assert.Equal(Id(22), recovered.LastCommitId);
        }
        /// <summary>Both explicit durability barriers precede acknowledgement, even with immediately completed writes.</summary>
        [Fact] public void NeitherDataWriteNorFirstFlushAcknowledgesTransaction() {
            using var io = new MemoryPaintStoreIo(Id(999)); using var initial = Recover(io);
            using var writer = new PaintStoreWriter(io, Options(), initial);
            writer.Seal(Begin(writer, 1, Array.Empty<string>())); io.HoldFlushNumber = 1;
            for (int i = 0; i < 1000 && io.FlushStarted < 1; i++) writer.Advance();
            Assert.Equal(1, io.FlushStarted); Assert.Equal(0, writer.LastConfirmedSequence);
            io.HoldFlushNumber = 2;
            for (int i = 0; i < 10000 && io.FlushStarted < 2; i++) writer.Advance();
            Assert.Equal(2, io.FlushStarted); Assert.Equal(0, writer.LastConfirmedSequence);
            Assert.Equal(1, writer.PendingCount); io.HoldFlushNumber = 0; Drain(writer);
            Assert.Equal(1, writer.LastConfirmedSequence);
        }
        /// <summary>A missing dependency stops publication and retains all later accepted payloads.</summary>
        [Fact] public void MissingDependencyBlocksWithoutDiscardingDependents() {
            using var io = new MemoryPaintStoreIo(Id(999)); using var initial = Recover(io);
            using var writer = new PaintStoreWriter(io, Options(), initial);
            writer.Seal(Begin(writer, 1, new[] {Id(777)})); writer.Seal(Begin(writer, 2, Array.Empty<string>())); Drain(writer);
            Assert.True(writer.HasFailure); Assert.Equal(2, writer.PendingCount); Assert.Equal(0, writer.LastConfirmedSequence);
            using var recovered = Recover(io); Assert.False(recovered.HasFailure); Assert.Equal(0, recovered.LastConfirmedSequence);
        }
        /// <summary>Complete data without its commit is not visible after a simulated power interruption.</summary>
        [Fact] public void CrashBeforeCommitRecoversOnlyPriorConfirmation() {
            using var io = new MemoryPaintStoreIo(Id(999)); using var initial = Recover(io);
            using var writer = new PaintStoreWriter(io, Options(), initial);
            writer.Seal(Begin(writer, 1, Array.Empty<string>())); io.HoldFlushNumber = 1;
            for (int i = 0; i < 1000 && io.FlushStarted < 1; i++) writer.Advance();
            using var crashed = io.Crash(false); using var recovered = Recover(crashed);
            Assert.False(recovered.HasFailure); Assert.Equal(0, recovered.LastConfirmedSequence);
        }
        /// <summary>An uncertain final flush cannot report success, and reopening resolves a commit that reached storage.</summary>
        [Fact] public void IndeterminateCommitIsRecoveredWithoutDuplicateRetry() {
            using var io = new MemoryPaintStoreIo(Id(999)); using var initial = Recover(io);
            using var writer = new PaintStoreWriter(io, Options(), initial);
            writer.Seal(Begin(writer, 1, Array.Empty<string>())); io.FailFlushNumber = 2; Drain(writer);
            Assert.True(writer.HasFailure); Assert.True(writer.IsIndeterminate); Assert.Equal(0, writer.LastConfirmedSequence);
            using var crashed = io.Crash(true); using var recovered = Recover(crashed);
            Assert.False(recovered.HasFailure); Assert.Equal(1, recovered.LastConfirmedSequence);
            using var retry = new PaintStoreWriter(crashed, Options(), recovered); long length = crashed.Length;
            Assert.Throws<InvalidOperationException>(() => retry.TryBegin(Id(10), Id(11), Id(12), 4096, out long duplicate));
            Assert.Equal(length, crashed.Length);
        }
        /// <summary>Every byte cut of a valid transaction exposes zero or one complete transaction, never partial state.</summary>
        [Fact] public void EveryInterruptionBoundaryIsAtomic() {
            using var io = new MemoryPaintStoreIo(Id(999)); using var initial = Recover(io);
            using var writer = new PaintStoreWriter(io, Options(), initial); writer.Seal(Begin(writer, 1, Array.Empty<string>())); Drain(writer);
            byte[] complete = io.Snapshot();
            for (int length = 64; length <= complete.Length; length++) {
                using var cut = new MemoryPaintStoreIo(complete.Take(length).ToArray()); using var recovered = Recover(cut);
                Assert.False(recovered.HasFailure); Assert.Equal(length == complete.Length ? 1 : 0, recovered.LastConfirmedSequence);
            }
        }
        /// <summary>A committed resource mutation cannot be hidden by rebuilding a derived index.</summary>
        [Fact] public void CorruptCommittedPayloadReportsIntegrityFailure() {
            using var io = new MemoryPaintStoreIo(Id(999)); using var initial = Recover(io);
            using var writer = new PaintStoreWriter(io, Options(), initial); writer.Seal(Begin(writer, 1, Array.Empty<string>())); Drain(writer);
            byte[] bytes = io.Snapshot(); bytes[64 + 80] ^= 1;
            using var corrupt = new MemoryPaintStoreIo(bytes); using var recovered = Recover(corrupt);
            Assert.True(recovered.HasFailure); Assert.Equal(0, recovered.LastConfirmedSequence);
        }
        /// <summary>Buffered events cannot bypass the configurable distance window while its first event is delayed.</summary>
        [Fact] public void LateEventPinsActualWriterWindow() {
            using var io = new MemoryPaintStoreIo(Id(999)); using var initial = Recover(io);
            using var writer = new PaintStoreWriter(io, Options(2), initial);
            Begin(writer, 1, Array.Empty<string>()); writer.Seal(Begin(writer, 2, Array.Empty<string>()));
            for (int i = 0; i < 30; i++) writer.Advance();
            Assert.False(writer.TryBegin(Id(30), Id(31), Id(32), 4096, out long refused)); Assert.Equal(0, refused);
            Assert.Equal(2, writer.PendingCount);
        }
        /// <summary>Short native reads do not truncate a record or change the verified confirmation.</summary>
        [Fact] public void RecoveryHandlesShortReadsAndInternalDependencies() {
            using var io = new MemoryPaintStoreIo(Id(999)); using var initial = Recover(io);
            using var writer = new PaintStoreWriter(io, Options(), initial);
            Assert.True(writer.TryBegin(Id(10), Id(11), Id(12), 4096, out long first));
            writer.AddRecord(first, PaintStoreRecordKind.Edit, Id(13), new[] {Id(14)}, new byte[] {1});
            writer.AddRecord(first, PaintStoreRecordKind.ResourceChunk, Id(14), Array.Empty<string>(), new byte[] {2});
            writer.Seal(first); Drain(writer); Assert.False(writer.HasFailure);
            io.ReadChunk = 3; using var recovered = Recover(io); Assert.False(recovered.HasFailure); Assert.Equal(1, recovered.LastConfirmedSequence);
        }
        /// <summary>A physically present orphan cannot satisfy dependency durability.</summary>
        [Fact] public void OrphanedDataIsNotACommittedDependency() {
            using var io = new MemoryPaintStoreIo(Id(999));
            using var orphan = new PaintStoreRecord(PaintStoreRecordKind.ResourceChunk, Id(777), Id(778), 1, Array.Empty<string>(), new byte[] {3});
            using var append = io.BeginAppend(PaintStoreFormat.EncodeRecord(orphan, 1024)); append.Advance();
            using var initial = Recover(io); using var writer = new PaintStoreWriter(io, Options(), initial);
            writer.Seal(Begin(writer, 1, new[] {Id(777)})); Drain(writer);
            Assert.True(writer.HasFailure); Assert.Equal(0, writer.LastConfirmedSequence);
        }
        /// <summary>Recomputing CRC after tampering cannot defeat the manifest's cryptographic member identity.</summary>
        [Fact] public void MemberHashDetectsTamperingWithValidCrc() {
            using var io = new MemoryPaintStoreIo(Id(999)); using var initial = Recover(io);
            using var writer = new PaintStoreWriter(io, Options(), initial); writer.Seal(Begin(writer, 1, Array.Empty<string>())); Drain(writer);
            byte[] bytes = io.Snapshot(); bytes[144] ^= 1;
            uint crc = PaintStoreCrc32C.Compute(bytes, 64, 81);
            for (int i = 0; i < 4; i++) bytes[145 + i] = (byte)(crc >> (i * 8));
            using var tampered = new MemoryPaintStoreIo(bytes); using var recovered = Recover(tampered);
            Assert.True(recovered.HasFailure); Assert.Equal(0, recovered.LastConfirmedSequence);
        }
        /// <summary>Each cut of a second transaction preserves the first confirmation and never half-publishes the second.</summary>
        [Fact] public void TruncatedSecondTransactionRetainsFirstCommit() {
            using var io = new MemoryPaintStoreIo(Id(999)); using var initial = Recover(io);
            using var writer = new PaintStoreWriter(io, Options(), initial); writer.Seal(Begin(writer, 1, Array.Empty<string>())); Drain(writer);
            int prefix = (int)io.Length; writer.Seal(Begin(writer, 2, new[] {Id(13)})); Drain(writer); Assert.False(writer.HasFailure);
            byte[] bytes = io.Snapshot();
            for (int length = prefix; length <= bytes.Length; length++) {
                using var cut = new MemoryPaintStoreIo(bytes.Take(length).ToArray()); using var recovered = Recover(cut);
                Assert.False(recovered.HasFailure); Assert.Equal(length == bytes.Length ? 2 : 1, recovered.LastConfirmedSequence);
            }
        }
        /// <summary>Failed append leaves all accepted events resident and exposes the torn tail on reopening.</summary>
        [Fact] public void TornAppendPreservesPendingEvents() {
            using var io = new MemoryPaintStoreIo(Id(999)); using var initial = Recover(io);
            using var writer = new PaintStoreWriter(io, Options(), initial);
            writer.Seal(Begin(writer, 1, Array.Empty<string>())); writer.Seal(Begin(writer, 2, Array.Empty<string>()));
            io.FailAppendNumber = 1; io.TornAppendBytes = 17; Drain(writer);
            Assert.True(writer.HasFailure); Assert.False(writer.IsIndeterminate); Assert.Equal(2, writer.PendingCount);
            using var recovered = Recover(io); Assert.True(recovered.HasIncompleteTail); Assert.Equal(0, recovered.LastConfirmedSequence);
            Assert.Throws<ArgumentException>(() => new PaintStoreWriter(io, Options(), recovered));
        }
        /// <summary>Derived index payload damage does not prevent independently verified commit reconstruction.</summary>
        [Fact] public void CorruptDerivedIndexIsIgnoredDuringRecovery() {
            using var io = new MemoryPaintStoreIo(Id(999)); using var initial = Recover(io);
            using var writer = new PaintStoreWriter(io, Options(), initial); writer.Seal(Begin(writer, 1, Array.Empty<string>())); Drain(writer);
            using var index = new PaintStoreRecord(PaintStoreRecordKind.Index, Id(888), Id(889), 1, Array.Empty<string>(), new byte[] {9});
            byte[] badIndex = PaintStoreFormat.EncodeRecord(index, 1024); badIndex[80] ^= 1;
            using var append = io.BeginAppend(badIndex); append.Advance();
            using var recovered = Recover(io); Assert.False(recovered.HasFailure); Assert.Equal(1, recovered.LastConfirmedSequence);
        }
        /// <summary>Canceling a later event must not conceal a prior event's completed durability acknowledgement.</summary>
        [Fact] public void LaterProducerBlockDoesNotFreezeEarlierCommit() {
            using var io = new MemoryPaintStoreIo(Id(999)); using var initial = Recover(io);
            using var writer = new PaintStoreWriter(io, Options(), initial);
            long first = Begin(writer, 1, Array.Empty<string>()), second = Begin(writer, 2, Array.Empty<string>());
            writer.Seal(first); writer.Seal(second); writer.BlockEvent(second);
            for (int i = 0; i < 10000 && writer.LastConfirmedSequence == 0; i++) writer.Advance();
            Assert.Equal(1, writer.LastConfirmedSequence); Assert.Equal(1, writer.PendingCount);
            writer.ResolveEvent(second); Drain(writer); Assert.Equal(2, writer.LastConfirmedSequence);
        }
        /// <summary>Once confirmation append begins, cancellation cannot pretend the transaction is still cancelable.</summary>
        [Fact] public void InFlightCommitCannotBeCanceledAsUnpublished() {
            using var io = new MemoryPaintStoreIo(Id(999)); using var initial = Recover(io);
            using var writer = new PaintStoreWriter(io, Options(), initial); long first = Begin(writer, 1, Array.Empty<string>()); writer.Seal(first);
            io.HoldFlushNumber = 2;
            for (int i = 0; i < 10000 && io.FlushStarted < 2; i++) writer.Advance();
            Assert.Equal(2, io.FlushStarted); Assert.Throws<InvalidOperationException>(() => writer.BlockEvent(first));
            io.HoldFlushNumber = 0; Drain(writer); Assert.Equal(1, writer.LastConfirmedSequence);
        }
        /// <summary>Non-adjacent reuse of a commit record identity cannot create an ambiguous confirmed chain.</summary>
        [Fact] public void WriterRejectsReusedCommitIdentity() {
            using var io = new MemoryPaintStoreIo(Id(999)); using var initial = Recover(io);
            using var writer = new PaintStoreWriter(io, Options(), initial);
            writer.Seal(Begin(writer, 1, Array.Empty<string>())); Drain(writer);
            writer.Seal(Begin(writer, 2, Array.Empty<string>())); Drain(writer);
            Assert.True(writer.TryBegin(Id(30), Id(31), Id(12), 4096, out long third));
            writer.AddRecord(third, PaintStoreRecordKind.Edit, Id(33), Array.Empty<string>(), new byte[] {3}); writer.Seal(third); Drain(writer);
            Assert.True(writer.HasFailure); Assert.Equal(2, writer.LastConfirmedSequence);
            using var recovered = Recover(io); Assert.False(recovered.HasFailure); Assert.Equal(2, recovered.LastConfirmedSequence);
        }
        /// <summary>Reader validation must reject forged reused identities even when every hash and CRC is internally consistent.</summary>
        [Fact] public void RecoveryRejectsReusedCommitIdentityIndependentlyOfWriter() {
            using var io = new MemoryPaintStoreIo(Id(999)); using var initial = Recover(io);
            using var writer = new PaintStoreWriter(io, Options(), initial);
            writer.Seal(Begin(writer, 1, Array.Empty<string>())); Drain(writer); writer.Seal(Begin(writer, 2, Array.Empty<string>())); Drain(writer);
            using var before = Recover(io);
            using var member = new PaintStoreRecord(PaintStoreRecordKind.Edit, Id(33), Id(30), 3, Array.Empty<string>(), new byte[] {3});
            byte[] memberBytes = PaintStoreFormat.EncodeRecord(member, 1024);
            using var manifest = new PaintStoreManifest(new[] {Id(33)}, new[] {PaintStoreSha256.Hash(memberBytes)}, 1);
            using var manifestRecord = manifest.CreateRecord(Id(31), Id(30), 3);
            byte[] manifestBytes = PaintStoreFormat.EncodeRecord(manifestRecord, 1024);
            var link = new PaintStoreCommit(Id(31), PaintStoreSha256.Hash(manifestBytes), before.LastCommitId, before.LastCommitHash);
            using var commit = link.CreateRecord(Id(12), Id(30), 3);
            using var dataWrite = io.BeginAppend(memberBytes); dataWrite.Advance();
            using var manifestWrite = io.BeginAppend(manifestBytes); manifestWrite.Advance();
            using var commitWrite = io.BeginAppend(PaintStoreFormat.EncodeRecord(commit, 1024)); commitWrite.Advance();
            using var recovered = Recover(io); Assert.True(recovered.HasFailure); Assert.Equal(2, recovered.LastConfirmedSequence);
        }
        /// <summary>Retry of an older confirmed event is rejected before any orphan bytes are appended.</summary>
        [Fact] public void OlderRetryDoesNotAppendOrphanData() {
            using var io = new MemoryPaintStoreIo(Id(999)); using var initial = Recover(io);
            using var writer = new PaintStoreWriter(io, Options(), initial);
            writer.Seal(Begin(writer, 1, Array.Empty<string>())); Drain(writer); writer.Seal(Begin(writer, 2, Array.Empty<string>())); Drain(writer);
            long length = io.Length;
            Assert.True(writer.TryBegin(Id(10), Id(31), Id(32), 4096, out long retry));
            writer.AddRecord(retry, PaintStoreRecordKind.Edit, Id(33), Array.Empty<string>(), new byte[] {1}); writer.Seal(retry); Drain(writer);
            Assert.True(writer.HasFailure); Assert.Equal(length, io.Length); Assert.Equal(2, writer.LastConfirmedSequence);
        }
        /// <summary>A pending later append/lookup may finish safely but cannot block the earlier event forever.</summary>
        [Fact] public void BlockingActiveLaterPreparationStillAllowsEarlierCommit() {
            using var io = new MemoryPaintStoreIo(Id(999)); using var initial = Recover(io);
            using var writer = new PaintStoreWriter(io, Options(), initial);
            long first = Begin(writer, 1, Array.Empty<string>()), second = Begin(writer, 2, Array.Empty<string>());
            writer.Seal(second); writer.Advance(); writer.Seal(first); writer.BlockEvent(second);
            for (int i = 0; i < 10000 && writer.LastConfirmedSequence == 0; i++) writer.Advance();
            Assert.Equal(1, writer.LastConfirmedSequence); Assert.Equal(1, writer.PendingCount);
            writer.ResolveEvent(second); Drain(writer); Assert.Equal(2, writer.LastConfirmedSequence);
        }
        /// <summary>Byte pressure stops the real writer before its independent event-count capacity is exhausted.</summary>
        [Fact] public void RealWriterByteBudgetIsIndependentAndAcceptedMembersSurviveOverflow() {
            using var io = new MemoryPaintStoreIo(Id(999)); using var initial = Recover(io);
            using var writer = new PaintStoreWriter(io, new PaintStoreWriterOptions(32, 32768, 1024, 16384), initial);
            long first = Begin(writer, 1, Array.Empty<string>()); Begin(writer, 2, Array.Empty<string>());
            Assert.False(writer.TryBegin(Id(30), Id(31), Id(32), 4096, out long refused)); Assert.Equal(2, writer.PendingCount);
            Assert.Throws<InvalidOperationException>(() => writer.AddRecord(first, PaintStoreRecordKind.Edit, Id(15), Array.Empty<string>(), new byte[1024]));
            writer.Seal(first);
            for (int i = 0; i < 10000 && writer.LastConfirmedSequence == 0; i++) writer.Advance();
            Assert.Equal(1, writer.LastConfirmedSequence); Assert.False(writer.HasFailure);
        }
        /// <summary>Portable hashing matches independent standard vectors, including a borrowed slice.</summary>
        [Fact] public void PortableHashMatchesStandardVectors() {
            Assert.Equal("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", PaintStoreSha256.Hash(Array.Empty<byte>()));
            Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", PaintStoreSha256.Hash(new byte[] {0,97,98,99,0}, 1, 3));
        }
    }
}

namespace helengine.painting {
    /// <summary>Exclusive file session; the caller must durably publish its initial header before opening a writer.</summary>
    public interface IPaintStoreIo {
        /// <summary>Worker-maintained current byte length, never a blocking filesystem query.</summary>
        long Length { get; }
        /// <summary>Whether this session still holds exclusive append access to the original file identity.</summary>
        bool HasExclusiveLease { get; }
        /// <summary>Begins a bounded range read; successful short reads are explicitly reported.</summary>
        [NativeOwnedReturn] IPaintStoreIoOperation BeginRead(long offset, int count);
        /// <summary>Copies one bounded frame before returning; a successful append reports its actual offset and count.</summary>
        [NativeOwnedReturn] IPaintStoreIoOperation BeginAppend([NativeNoEscape] byte[] bytes);
        /// <summary>Begins a platform durability barrier for all earlier writes on this session.</summary>
        [NativeOwnedReturn] IPaintStoreIoOperation BeginFlush();
    }
}

"""Independent-packet PlayStation SPU ADPCM encoding and decoding."""

COEFFICIENTS = ((0, 0), (60, 0), (115, -52), (98, -55), (122, -60))


def clamp(value):
    """Saturate the reconstructed sample to the SPU signed 16-bit range."""
    return max(-32768, min(32767, value))


def decode_spu_packet(data):
    """Decode one resettable packet, rejecting unsupported predictors or flags."""
    if len(data) % 16:
        raise ValueError("SPU payload must contain complete 16-byte blocks")
    samples = []
    previous = previous2 = 0
    for offset in range(0, len(data), 16):
        control, flags = data[offset:offset + 2]
        predictor, shift = control >> 4, control & 15
        if predictor > 4 or shift > 12 or flags or (offset == 0 and predictor):
            raise ValueError("Invalid SPU predictor, shift, reset or flags")
        coefficient1, coefficient2 = COEFFICIENTS[predictor]
        for packed in data[offset + 2:offset + 16]:
            for nibble in (packed & 15, packed >> 4):
                signed = nibble if nibble < 8 else nibble - 16
                sample = clamp(((signed << 12) >> shift) + ((previous * coefficient1 + previous2 * coefficient2 + 32) >> 6))
                samples.append(sample)
                previous2, previous = previous, sample
    return samples


def encode_spu_packet(samples):
    """Select a low-error predictor per block, forcing predictor zero at packet start."""
    if not samples or len(samples) % 28:
        raise ValueError("SPU input must contain a nonempty multiple of 28 samples")
    output = bytearray()
    previous = previous2 = 0
    for offset in range(0, len(samples), 28):
        block = samples[offset:offset + 28]
        best = None
        for predictor in (range(1) if offset == 0 else range(5)):
            coefficient1, coefficient2 = COEFFICIENTS[predictor]
            # Estimate residual range, then evaluate adjacent quantization steps.
            p1, p2 = previous, previous2
            peak = 0
            for sample in block:
                peak = max(peak, abs(sample - ((p1 * coefficient1 + p2 * coefficient2 + 32) >> 6)))
                p2, p1 = p1, sample
            shift = 0
            while shift < 12 and peak <= (7 << (11 - shift)):
                shift += 1
            for candidate_shift in range(max(0, shift - 1), min(12, shift + 1) + 1):
                p1, p2 = previous, previous2
                error = 0
                nibbles = []
                step = 1 << (12 - candidate_shift)
                for sample in block:
                    predicted = (p1 * coefficient1 + p2 * coefficient2 + 32) >> 6
                    residual = sample - predicted
                    nibble = max(-8, min(7, (residual + step // 2) // step))
                    reconstructed = clamp(predicted + nibble * step)
                    error += (sample - reconstructed) ** 2
                    nibbles.append(nibble & 15)
                    p2, p1 = p1, reconstructed
                if best is None or error < best[0]:
                    best = (error, predictor, candidate_shift, nibbles, p1, p2)
        _, predictor, shift, nibbles, previous, previous2 = best
        output.extend((predictor << 4 | shift, 0))
        output.extend(nibbles[index] | nibbles[index + 1] << 4 for index in range(0, 28, 2))
    return bytes(output)

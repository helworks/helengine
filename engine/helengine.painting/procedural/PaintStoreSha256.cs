using System;
using System.Text;
using helengine;

namespace helengine.painting {
    /// <summary>Portable incremental SHA256 with bounded working memory and no platform cryptography dependency.</summary>
    public sealed class PaintStoreSha256 : IDisposable {
        /// <summary>Owned eight-word digest state.</summary>
        [NativeOwnedMember] uint[] State;
        /// <summary>Owned sixty-four-word compression schedule.</summary>
        [NativeOwnedMember] uint[] Words;
        /// <summary>Owned pending message block.</summary>
        [NativeOwnedMember] byte[] Block;
        /// <summary>Owned standard SHA256 round constants.</summary>
        [NativeOwnedMember] uint[] Constants;
        /// <summary>Number of bytes currently buffered in the message block.</summary>
        int Used;
        /// <summary>Total original message bytes, before final padding.</summary>
        ulong ByteCount;
        /// <summary>Cached completed lowercase digest; null while appending.</summary>
        string Digest;
        /// <summary>Initializes the standard SHA256 IV and reusable compression storage.</summary>
        public PaintStoreSha256() {
            State=new uint[]{0x6a09e667,0xbb67ae85,0x3c6ef372,0xa54ff53a,0x510e527f,0x9b05688c,0x1f83d9ab,0x5be0cd19};
            Words=new uint[64];Block=new byte[64];
            Constants=new uint[]{0x428a2f98,0x71374491,0xb5c0fbcf,0xe9b5dba5,0x3956c25b,0x59f111f1,0x923f82a4,0xab1c5ed5,0xd807aa98,0x12835b01,0x243185be,0x550c7dc3,0x72be5d74,0x80deb1fe,0x9bdc06a7,0xc19bf174,0xe49b69c1,0xefbe4786,0x0fc19dc6,0x240ca1cc,0x2de92c6f,0x4a7484aa,0x5cb0a9dc,0x76f988da,0x983e5152,0xa831c66d,0xb00327c8,0xbf597fc7,0xc6e00bf3,0xd5a79147,0x06ca6351,0x14292967,0x27b70a85,0x2e1b2138,0x4d2c6dfc,0x53380d13,0x650a7354,0x766a0abb,0x81c2c92e,0x92722c85,0xa2bfe8a1,0xa81a664b,0xc24b8b70,0xc76c51a3,0xd192e819,0xd6990624,0xf40e3585,0x106aa070,0x19a4c116,0x1e376c08,0x2748774c,0x34b0bcb5,0x391c0cb3,0x4ed8aa4a,0x5b9cca4f,0x682e6ff3,0x748f82ee,0x78a5636f,0x84c87814,0x8cc70208,0x90befffa,0xa4506ceb,0xbef9a3f7,0xc67178f2};
        }
        /// <summary>Hashes complete bytes, releasing compression memory before returning the digest.</summary>
        public static string Hash([NativeNoEscape] byte[] bytes) { PaintStoreSha256 hash=new PaintStoreSha256();try{hash.Append(bytes,0,bytes.Length);return hash.Finish();}finally{NativeOwnership.DisposeAndRelease(ref hash);} }
        /// <summary>Hashes a bounded slice without making a second record-sized buffer.</summary>
        public static string Hash([NativeNoEscape] byte[] bytes,int offset,int count) { PaintStoreSha256 hash=new PaintStoreSha256();try{hash.Append(bytes,offset,count);return hash.Finish();}finally{NativeOwnership.DisposeAndRelease(ref hash);} }
        /// <summary>Consumes a borrowed byte slice without retaining its buffer or allocating per block.</summary>
        public void Append([NativeNoEscape] byte[] bytes,int offset,int count) {
            if(Block==null||Digest!=null){throw new InvalidOperationException("SHA256 is completed or disposed.");}
            if(bytes==null||offset<0||count<0||offset>bytes.Length-count){throw new ArgumentOutOfRangeException("count");}
            ByteCount+=(ulong)count;
            for(int i=0;i<count;i++){Block[Used++]=bytes[offset+i];if(Used==64){Compress();Used=0;}}
        }
        /// <summary>Finalizes padding in bounded storage and returns the same lowercase digest on subsequent calls.</summary>
        public string Finish() {
            if(Block==null){throw new ObjectDisposedException("PaintStoreSha256");}if(Digest!=null){return Digest;}
            ulong bits=ByteCount*8;byte[] padding=new byte[128];
            try {int count=Used<56?64-Used:128-Used;padding[0]=128;for(int i=0;i<8;i++){padding[count-1-i]=(byte)(bits>>(i*8));}Append(padding,0,count);}
            finally{NativeOwnership.Release(ref padding);}
            StringBuilder text=new StringBuilder(64);
            try{string hex="0123456789abcdef";for(int i=0;i<8;i++){for(int shift=28;shift>=0;shift-=4){text.Append(hex[(int)((State[i]>>shift)&15)]);}}Digest=text.ToString();return Digest;}
            finally{NativeOwnership.Release(ref text);}
        }
        /// <summary>Compresses one standard big-endian message block using unsigned modular arithmetic.</summary>
        void Compress(){unchecked{
            for(int i=0;i<16;i++){int b=i*4;Words[i]=((uint)Block[b]<<24)|((uint)Block[b+1]<<16)|((uint)Block[b+2]<<8)|Block[b+3];}
            for(int i=16;i<64;i++){uint x=Words[i-15],y=Words[i-2];Words[i]=Words[i-16]+(Rotate(x,7)^Rotate(x,18)^(x>>3))+Words[i-7]+(Rotate(y,17)^Rotate(y,19)^(y>>10));}
            uint a=State[0],b0=State[1],c=State[2],d=State[3],e=State[4],f=State[5],g=State[6],h=State[7];
            for(int i=0;i<64;i++){uint t1=h+(Rotate(e,6)^Rotate(e,11)^Rotate(e,25))+((e&f)^((~e)&g))+Constants[i]+Words[i];uint t2=(Rotate(a,2)^Rotate(a,13)^Rotate(a,22))+((a&b0)^(a&c)^(b0&c));h=g;g=f;f=e;e=d+t1;d=c;c=b0;b0=a;a=t1+t2;}
            State[0]+=a;State[1]+=b0;State[2]+=c;State[3]+=d;State[4]+=e;State[5]+=f;State[6]+=g;State[7]+=h;
        }}
        /// <summary>Rotates an unsigned word right by a nonzero count less than thirty-two.</summary>
        static uint Rotate(uint value,int count){return (value>>count)|(value<<(32-count));}
        /// <summary>Releases all explicitly owned native working arrays.</summary>
        public void Dispose(){NativeOwnership.Release(ref State);NativeOwnership.Release(ref Words);NativeOwnership.Release(ref Block);NativeOwnership.Release(ref Constants);}
    }
}


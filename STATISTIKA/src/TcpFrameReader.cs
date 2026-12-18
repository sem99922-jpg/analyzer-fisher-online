using System.Buffers.Binary;
using FisherLogger;
namespace Statistika;
internal static class TcpFrameReader
{
    public static TcpSegment? Read(byte[] p,DateTime at)
    {
        if(p.Length<54||p[12]!=8||p[13]!=0)return null;
        int ip=14,ihl=(p[ip]&15)*4;if(ihl<20||p.Length<ip+ihl+20||p[ip+9]!=6)return null;
        int total=BinaryPrimitives.ReadUInt16BigEndian(p.AsSpan(ip+2,2));
        int tcp=ip+ihl,thl=(p[tcp+12]>>4)*4;if(thl<20||p.Length<tcp+thl)return null;
        int src=BinaryPrimitives.ReadUInt16BigEndian(p.AsSpan(tcp,2)),dst=BinaryPrimitives.ReadUInt16BigEndian(p.AsSpan(tcp+2,2));
        if(src!=9205&&dst!=9205)return null;
        int start=tcp+thl,len=Math.Min(p.Length-start,Math.Max(0,total-ihl-thl));
        string sip=$"{p[ip+12]}.{p[ip+13]}.{p[ip+14]}.{p[ip+15]}",dip=$"{p[ip+16]}.{p[ip+17]}.{p[ip+18]}.{p[ip+19]}";
        return new TcpSegment{ConnKey=$"{sip}:{src}->{dip}:{dst}",FromServer=src==9205,Seq=BinaryPrimitives.ReadUInt32BigEndian(p.AsSpan(tcp+4,4)),Ack=BinaryPrimitives.ReadUInt32BigEndian(p.AsSpan(tcp+8,4)),Flags=p[tcp+13],Timestamp=at,Payload=len>0?p.AsSpan(start,len).ToArray():Array.Empty<byte>()};
    }
}
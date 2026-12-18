using System.Buffers.Binary;
namespace Statistika;
// Пассивный разбор сетевых событий: программа не отправляет пакеты и не вмешивается в игровой трафик.
public sealed class GamePacketReader
{
    private readonly LocalCatalog _catalog;
    private readonly Dictionary<int, CastContext> _lastCast = new();
    public event Action<CatchRecord>? BiteFound;
    public event Action<string>? Diagnostic;
    private sealed record CastContext(int LocationId,int Rod,long BaitUid,double X,double Y,double Z,DateTime At);
    public GamePacketReader(LocalCatalog catalog)=>_catalog=catalog;
    public void ProcessEthernet(byte[] packet, DateTime at)
    {
        try
        {
            if(packet.Length<54 || packet[12]!=0x08 || packet[13]!=0x00) return;
            int ip=14, ihl=(packet[ip]&15)*4;
            if(ihl<20 || packet.Length<ip+ihl+20 || packet[ip+9]!=6) return;
            int tcp=ip+ihl, src=BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(tcp,2)), dst=BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(tcp+2,2));
            if(src!=9205 && dst!=9205) return;
            int thl=(packet[tcp+12]>>4)*4, start=tcp+thl;
            if(thl<20 || start>=packet.Length) return;
            byte[] payload=packet[start..];
            foreach(var frame in ExtractFrames(payload)) DecodeFrame(frame,at,src==9205);
        }
        catch(Exception ex){ Diagnostic?.Invoke("Пакет пропущен: "+ex.Message); }
    }
    private static IEnumerable<byte[]> ExtractFrames(byte[] p)
    {
        int pos=0;
        while(pos+9<=p.Length)
        {
            int m=Array.IndexOf(p,(byte)0xFB,pos); if(m<0 || m+8>p.Length) yield break;
            uint len=BinaryPrimitives.ReadUInt32BigEndian(p.AsSpan(m+1,4));
            if(p[m+7]!=0xF3 || len<20 || len>10000 || m+len>p.Length){pos=m+1;continue;}
            yield return p.AsSpan(m,(int)len).ToArray(); pos=m+(int)len;
        }
    }
    private void DecodeFrame(byte[] f,DateTime at,bool fromServer)
    {
        if(f.Length<20) return; byte kind=f[8]; var cmd=DecodePhoton(f,kind); if(cmd is null) return;
        int command=cmd.Value.Command; byte[] d=cmd.Value.Data;
        if(!fromServer && kind==2 && command==1120 && d.Length==112)
        {
            int loc=BitConverter.ToInt32(d,0), rod=BitConverter.ToInt32(d,4); long bait=BitConverter.ToInt64(d,72);
            double x=BitConverter.ToDouble(d,16), y=BitConverter.ToDouble(d,24), z=BitConverter.ToDouble(d,32);
            if(rod>=0 && rod<=15) _lastCast[rod]=new CastContext(loc,rod,bait,x,y,z,at);
        }
        else if(fromServer && kind==3 && command==1120 && d.Length>=25 && d[4]==1)
        {
            int rod=BitConverter.ToInt32(d,0), weight=BitConverter.ToInt32(d,5), slen=BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(9,2));
            if(weight<=0 || weight>200000 || 11+slen+24>d.Length) return;
            int fish=BitConverter.ToInt32(d,11+slen+20); if(fish<=0) return;
            _lastCast.TryGetValue(rod,out var context);
            var bait=context is null ? ("Не определена","Не определено") : _catalog.Bait(context.BaitUid);
            var rec=new CatchRecord{At=at,Location=context is null?"Локация не определена":_catalog.Location(context.LocationId),LocationId=context?.LocationId??0,
                Fish=_catalog.Fish(fish),FishId=fish,Bait=bait.Item1,BaitUid=context?.BaitUid??0,BaitKind=bait.Item2,
                Coordinates=context is null?"Не определены":$"X {context.X:0.##}; Y {context.Y:0.##}; Z {context.Z:0.##}",WeightGrams=weight,EventType="Поимка",Evidence="s2c 1120 / flag 1"};
            BiteFound?.Invoke(rec);
        }
    }
    private static (int Command,byte[] Data)? DecodePhoton(byte[] f,byte kind)
    {
        try
        {
            int p=9; p++;
            if(kind==3){p+=2; if(p>=f.Length)return null; byte dbg=f[p++]; if(dbg!=0x2A && !Skip(f,ref p,dbg)) return null;}
            if(p+2>f.Length)return null;
            int n=BinaryPrimitives.ReadUInt16BigEndian(f.AsSpan(p,2)); p+=2; int? cmd=null; byte[]? data=null;
            for(int i=0;i<n;i++)
            {
                if(p+2>f.Length)return null; int key=f[p++]; byte type=f[p++]; object? v=Read(f,ref p,type);
                if(v is null)return null; if(key==1&&v is int c)cmd=c; if(key==3&&v is byte[] b)data=b;
            }
            return cmd is null?null:(cmd.Value,data??Array.Empty<byte>());
        }catch{return null;}
    }
    private static bool Skip(byte[] b,ref int p,byte t)=>Read(b,ref p,t) is not null;
    private static object? Read(byte[] b,ref int p,byte t)
    {
        int need=t switch{0x62 or 0x6F=>1,0x6B=>2,0x69 or 0x66=>4,0x6C or 0x64=>8,0x73=>2,0x78=>4,_=>0};
        if(t==0x2A)return ""; if(need==0 || p+need>b.Length)return null;
        switch(t)
        {
            case 0x62:return b[p++];
            case 0x6F:return b[p++]!=0;
            case 0x6B:{int v=BinaryPrimitives.ReadInt16BigEndian(b.AsSpan(p,2));p+=2;return v;}
            case 0x69:{int v=BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(p,4));p+=4;return v;}
            case 0x66:{int v=BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(p,4));p+=4;return BitConverter.Int32BitsToSingle(v);}
            case 0x6C:{long v=BinaryPrimitives.ReadInt64BigEndian(b.AsSpan(p,8));p+=8;return v;}
            case 0x64:{long v=BinaryPrimitives.ReadInt64BigEndian(b.AsSpan(p,8));p+=8;return BitConverter.Int64BitsToDouble(v);}
            case 0x73:{int n=BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(p,2));p+=2;if(p+n>b.Length)return null;string s=System.Text.Encoding.UTF8.GetString(b,p,n);p+=n;return s;}
            case 0x78:{int n=BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(p,4));p+=4;if(n<0||p+n>b.Length)return null;var a=b.AsSpan(p,n).ToArray();p+=n;return a;}
            default:return null;
        }
    }
}
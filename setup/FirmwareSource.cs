// The released wizard carries the 319 changed application bytes, not a full
// vendor image. The only allowed base is the exact Intel HEX from the R5 catalog.
using System;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Globalization;
using System.Security.Authentication;
using System.Threading.Tasks;

internal sealed class FirmwareSource {
    internal const string Url="https://www.xvalleyinno.top/AttackShark/Config/fwfiles/R5Ultra/JXC_R5_Ultra_8K_Mouse_840_APP_v0.00.12.00_20250627.hex";
    internal const string LocalName="original-mouse.hex";
    internal const string OriginalHash="59f1134d39f261636287c4c28f492b0819f2af850e3f094cc373e5e1d9021809";
    internal const int Length=394007;
    internal readonly byte[] Stock, Fade;
    FirmwareSource(byte[] stock, byte[] fade) {
        MouseUpdate.Verify(stock,fade);
        Stock=stock; Fade=fade;
    }
    static void Check(bool ok,string error) { if(!ok)throw new InvalidDataException(error); }
    internal static byte[] Changes() {
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("fade.delta")){
            Check(s!=null && s.Length==319*5,"Набор изменений HS2 Fade повреждён.");
            using(var r=new BinaryReader(s)) {
                var changes=r.ReadBytes(319*5);
                Check(changes.Length==319*5 && MouseUpdate.Hash(changes)==Payload.DeltaHash,
                      "Контрольная сумма изменений HS2 Fade не совпала.");
                return changes;
            }
        }
    }
    internal static FirmwareSource Parse(byte[] raw) {
        const string invalid="Нужен исходный HEX R5 Ultra 840 версии 00.00.12.00 без изменений. Проверьте файл original-mouse.hex.";
        Check(raw!=null && raw.Length==Length && MouseUpdate.Hash(raw)==OriginalHash,invalid);
        var stock=new byte[MouseUpdate.Size];
        int high=0, size=0; bool entry=false, end=false;
        using(var reader=new StringReader(Encoding.ASCII.GetString(raw))) {
            for(string row;(row=reader.ReadLine())!=null;) {
                Check(!end && row.Length>=11 && row[0]==':' && row.Length%2==1,invalid);
                var b=new byte[row.Length/2]; int sum=0;
                for(int i=0;i<b.Length;i++){
                    b[i]=byte.Parse(row.Substring(1+i*2,2),NumberStyles.HexNumber,CultureInfo.InvariantCulture);
                    sum+=b[i];
                }
                int n=b[0],addr=b[1]*256+b[2];
                Check((sum&255)==0 && n==b.Length-5,invalid);
                switch(b[3]){
                    case 4:
                        Check(n==2 && addr==0 && !entry,invalid);
                        high=(b[4]*256+b[5])<<16;break;
                    case 0:
                        Check(!entry && high+addr==MouseUpdate.Base+size && size+n<=stock.Length,invalid);
                        Buffer.BlockCopy(b,4,stock,size,n);size+=n;break;
                    case 5:
                        Check(!entry && addr==0 && n==4 && size==stock.Length &&
                            b[4]==0 && b[5]==2 && b[6]==0x72 && b[7]==1,invalid);
                        entry=true;break;
                    case 1:
                        Check(entry && addr==0 && n==0,invalid);end=true;break;
                    default:throw new InvalidDataException(invalid);
                }
            }
        }
        Check(end && size==stock.Length,invalid);
        return Apply(stock,Changes());
    }
    internal static FirmwareSource Apply(byte[] stock,byte[] delta){
        Check(stock!=null && stock.Length==MouseUpdate.Size && delta!=null && delta.Length==319*5,
              "Неверная длина данных R5.");
        var fade=(byte[])stock.Clone();
        int last=-1;
        for(int p=0;p<delta.Length;p+=5) {
            int offset=BitConverter.ToInt32(delta,p);
            Check(offset>last && offset<fade.Length && stock[offset]!=delta[p+4],"Неверный список изменений HS2 Fade.");
            fade[offset]=delta[p+4];last=offset;
        }
        return new FirmwareSource(stock,fade);
    }
    internal static async Task<FirmwareSource> Prepare(string directory,Func<Task<byte[]>> download){
        var path=Path.Combine(directory,LocalName);
        if(File.Exists(path)) {
            using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var reader=new BinaryReader(f)) {
                Check(f.Length==Length,"Проверьте размер original-mouse.hex рядом с мастером.");
                return Parse(reader.ReadBytes(Length));
            }
        }
        if(Directory.Exists(path))throw new IOException("Рядом с мастером вместо файла original-mouse.hex находится папка.");
        return Parse(await download().ConfigureAwait(false));
    }
    internal static async Task<byte[]> Download(){
        using(var handler=new HttpClientHandler{SslProtocols=SslProtocols.Tls12,AllowAutoRedirect=false,
                    UseCookies=false,UseDefaultCredentials=false})
        using(var client=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(25),MaxResponseContentBufferSize=Length}){
            try {return await client.GetByteArrayAsync(Url).ConfigureAwait(false);}
            catch(Exception e) when (e is HttpRequestException || e is TaskCanceledException || e is IOException) {
                throw new IOException("Не удалось получить оригинал из каталога веб-драйвера. Проверьте интернет или поместите проверенный original-mouse.hex рядом с мастером.",e);
            }
        }
    }
}

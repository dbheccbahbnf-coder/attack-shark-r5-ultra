using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Security.Cryptography;
using Map=System.Collections.Generic.Dictionary<string,object>;
internal static class FirmwareCatalog {
 internal const string Url="https://www.xvalleyinno.top/AttackShark/Config/env-models.json";
 static readonly string[] Keys={"Receiver4K8KFWFile_00","Receiver4K8KFWFile_01","DeviceFWFile_00"};
 static readonly string[] Parts={"Dongle_AT405","Dongle_820","Mouse_840"};
 static readonly string[] Labels={"AT405","820","840"};
 static readonly string[] Expected={
  "bbca5718c361dda01741cb42d16231a2a8ecc9715614767805e8f5c7f07115c9",
  "bbdac283ba5309bd2ff9f6aa36bc9519d83093029dc7266253e352cd3dcabf05",
  "59f1134d39f261636287c4c28f492b0819f2af850e3f094cc373e5e1d9021809"};
 static void Check(bool ok){if(!ok)throw new InvalidDataException("Состав каталога изменился. Версии не подтверждены.");}
 internal static object Parse(string source){
    var js=new JavaScriptSerializer {MaxJsonLength=262144,RecursionLimit=14};
    var rows=js.DeserializeObject(source.TrimStart('\uFEFF')) as object[];
    Check(rows!=null);
    var models=rows.OfType<Map>().Where(r=>r.ContainsKey("ModelEN")&&Equals(r["ModelEN"],"R5 Ultra")).ToArray();
    Check(models.Length==1);
    var m=models[0];
    foreach(var item in new[]{new[]{"VIDWired","373E"},new[]{"PIDWired","0046"},new[]{"VIDWireless4K8K","373E"},
      new[]{"PIDWireless4K8K","0047"},new[]{"FWFolder","R5Ultra"}})Check(m.ContainsKey(item[0])&&Equals(m[item[0]],item[1]));
    var versions=new string[3];
    for(int i=0;i<3;i++){
      Check(m.ContainsKey(Keys[i]));
      var match=Regex.Match(m[Keys[i]] as string??"", @"\AJXC_R5_Ultra_8K_"+Parts[i]+@"_APP_v([0-9]{1,3}(?:\.[0-9]{1,3}){3})_[0-9]{8}\.hex\z", RegexOptions.CultureInvariant);
      Check(match.Success);
      var ints=match.Groups[1].Value.Split('.').Select(Int32.Parse).ToArray();
      Check(ints.All(v=>v>=0&&v<=255)&&ints.Any(v=>v!=0));
      versions[i]=String.Join(".",ints.Select(v=>v.ToString("D2",System.Globalization.CultureInfo.InvariantCulture)));
    }
    return new {kind="online",versions,at=DateTime.Now.ToString("dd.MM.yyyy HH:mm")};
 }
 internal static async Task<object> Online(){
    using(var handler=new HttpClientHandler {SslProtocols=System.Security.Authentication.SslProtocols.Tls12,AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false})
    using(var client=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(15),MaxResponseContentBufferSize=262144}){
       var bytes=await client.GetByteArrayAsync(Url).ConfigureAwait(false);
       return Parse(new UTF8Encoding(false,true).GetString(bytes));
    }
 }
 internal static object Inspect(string path){
    if(!String.Equals(Path.GetExtension(path),".hex",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Выберите исходный файл HEX.");
    string sha;long size;
    using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
    using(var digest=SHA256.Create()){
       size=f.Length;
       if(size<=0||size>2097152)throw new InvalidDataException("Размер файла вне диапазона до 2 МБ.");
       sha=BitConverter.ToString(digest.ComputeHash(f)).Replace("-","").ToLowerInvariant();
    }
    int id=Array.IndexOf(Expected,sha);
    return new {kind="local",name=Path.GetFileName(path),size,hash=sha,slot=id,part=id<0?null:Labels[id],version=id<0?null:"00.00.12.00"};
 }
}
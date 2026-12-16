using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using System.Windows;

partial class Mode {
 const string releases="https://github.com/sunset051216/DeltaVT/releases/";
 static bool updating;
 static Version current=Assembly.GetExecutingAssembly().GetName().Version;
 static HttpWebRequest UpdateRequest(string path){
  // TargetFramework in Mode.cs enables the OS TLS policy for both update processes.
  var req=(HttpWebRequest)WebRequest.Create(releases+path);
  req.UserAgent="DeltaVT/"+current.ToString(3);
  req.Timeout=15000;req.ReadWriteTimeout=15000;
  return req;
 }
 static bool CanRetry(WebExceptionStatus status){
  return status==WebExceptionStatus.Timeout||status==WebExceptionStatus.ConnectFailure||
         status==WebExceptionStatus.ConnectionClosed||status==WebExceptionStatus.ReceiveFailure;
 }
 static byte[] Download(string path,int limit){
  try{return DownloadOnce(path,limit);}
  catch(WebException ex){
   if(!CanRetry(ex.Status))throw;
   // Only retry a transient transport error once, never bypass a TLS or signature failure.
   return DownloadOnce(path,limit);
  }
 }
 static byte[] DownloadOnce(string path,int limit){
  var req=UpdateRequest(path);
  using(var response=req.GetResponse())
  using(var stream=response.GetResponseStream())
  using(var bytes=new MemoryStream()){
   if(response.ResponseUri.Scheme!="https")throw new Exception("需要 HTTPS");
   byte[] buf=new byte[8192];int n;
   while((n=stream.Read(buf,0,buf.Length))>0){
    if(bytes.Length+n>limit)throw new Exception("更新文件过大");
    bytes.Write(buf,0,n);
   }
   return bytes.ToArray();
  }
 }
 static Version Validate(string manifest,out string digest){
  var m=Regex.Match(manifest.Trim(),@"\Av(\d+\.\d+\.\d+) ([a-f0-9]{64}) ([A-Za-z0-9+/=]+)\z");
  if(!m.Success)throw new InvalidDataException("更新清单格式无效");
  digest=m.Groups[2].Value;
  byte[] data=Encoding.ASCII.GetBytes("v"+m.Groups[1].Value+" "+digest);
  using(var r=Assembly.GetExecutingAssembly().GetManifestResourceStream("DeltaVT.cer"))
  using(var reader=new BinaryReader(r))
  using(var cert=new X509Certificate2(reader.ReadBytes((int)r.Length)))
  using(var rsa=(RSACryptoServiceProvider)cert.PublicKey.Key){
   if(!rsa.VerifyData(data,"SHA256",Convert.FromBase64String(m.Groups[3].Value)))throw new InvalidDataException("更新签名无效");
  }
  return new Version(m.Groups[1].Value);
 }
 static Version Latest(out string digest){
  return Validate(Encoding.ASCII.GetString(Download("latest/download/update.txt",2048)),out digest);
 }
 static async void CheckUpdate(bool managed,bool manual){
  var button=B("Update");button.IsEnabled=false;button.Content="正在检查更新";
  try{
   var version=await Task.Run(()=>{string hash;return Latest(out hash);});
   if(!w.IsVisible){button.Content="检查更新";return;}
   if(version<=current){
    button.Content="v"+current.ToString(3)+" · 已是最新";
    return;
   }
   button.Content="更新至 v"+version;
   if(!managed){MessageBox.Show(w,"请普通双击打开 DeltaVT 以使用自动更新。");return;}
   if(MessageBox.Show(w,"已发现 v"+version+"。退出并安装最新稳定版？\n将校验签名并保留旧版。启动设置不变。","DeltaVT 更新",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes){
    updating=true;w.Close();
   }
  }catch(Exception e){
   var web=e as WebException;
   string detail=e.Message;
   if(web!=null&&web.Status==WebExceptionStatus.Timeout)detail="连接 GitHub 超时，请稍后重试。";
   if(web!=null&&(web.Status==WebExceptionStatus.SecureChannelFailure||web.Status==WebExceptionStatus.TrustFailure))
    detail="无法与 GitHub 建立安全连接。请检查系统时间和网络连接，不要关闭证书验证。";
   button.Content="检查失败 · 重试";
   if(manual)MessageBox.Show(w,detail,"更新检查失败");
  }finally{button.IsEnabled=true;}
 }
 static void VerifyPayload(byte[] bytes,string hash){
  using(var sha=SHA256.Create())
   if(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant()!=hash)
    throw new InvalidDataException("更新文件校验失败");
 }
 static void InstallUpdate(){
  string hash;
  var version=Latest(out hash);
  if(version<=current)throw new InvalidDataException("版本无效");
  var bytes=Download("download/v"+version+"/DeltaVT.exe",8388608);
  VerifyPayload(bytes,hash);
  ReplaceVerified(Assembly.GetExecutingAssembly().Location,bytes);
  MessageBox.Show("已安装 v"+version+"。请重新打开 DeltaVT。");
 }
 static void ReplaceVerified(string path,byte[] bytes){
  var temp=path+"."+Guid.NewGuid()+".tmp";
  var old=path+"."+Guid.NewGuid()+".bak";
  using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(bytes,0,bytes.Length);
  File.Move(path,old);
  try{File.Move(temp,path);}
  catch{File.Move(old,path);throw;}
 }
 static void UpdateTests(){
  var req=UpdateRequest("latest/download/update.txt");
  if(ServicePointManager.SecurityProtocol!=SecurityProtocolType.SystemDefault||
     req.RequestUri.Scheme!=Uri.UriSchemeHttps)throw new Exception("update TLS policy");
  if(!CanRetry(WebExceptionStatus.Timeout)||CanRetry(WebExceptionStatus.SecureChannelFailure)||
     CanRetry(WebExceptionStatus.TrustFailure))throw new Exception("update retry policy");
  bool rejected=false;
  try{VerifyPayload(new byte[1],new string('a',64));}catch(InvalidDataException){rejected=true;}
  if(!rejected)throw new Exception("hash");
  try{ValidateInvalid();}catch(InvalidDataException){return;}
  throw new Exception("invalid signature accepted");
 }
 static void ValidateInvalid(){
  string ignored;
  Validate("v2.0.1 "+new string('a',64)+" "+Convert.ToBase64String(new byte[384]),out ignored);
 }
}

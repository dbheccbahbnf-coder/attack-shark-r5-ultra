using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

// Read-only probe. No profile query: the 0047 receiver can answer while the mouse is asleep.
internal static class ReceiverProbe
{
    internal static object Read(Func<MouseHardware.ILink> open) => Read(open,UsbStatus);

    internal static object Read(Func<MouseHardware.ILink> open,Func<object> readUsb)
    {
        lock(MouseHardware.Gate)
        {
            bool wired=false;
            var versions=new string[3];
            var leds=new bool?[3];
            string error="";
            object usb=null;
            try
            {
                using(var link=open())
                {
                    wired=link.Wired;
                    // Independent rounds keep same-command replies separated in time.
                    for(int round=0;round<2;round++)
                    {
                        for(byte id=(byte)(wired?2:0);id<=2;id++)
                        {
                            var v=Version(link,id);
                            if(round==0)versions[id]=v;
                            else if(versions[id]!=v)versions[id]=null;
                        }
                        if(!wired)for(byte p=1;p<=3;p++)
                        {
                            var state=Led(link,p);
                            if(round==0)leds[p-1]=state;
                            else if(leds[p-1]!=state)leds[p-1]=null;
                        }
                    }
                }
            }
            catch(Exception e)
            {
                // A failed or interrupted round cannot confirm any single sample.
                Array.Clear(versions,0,3);Array.Clear(leds,0,3);
                error=e.Message;
            }
            if(!wired)
            {
                try{usb=readUsb();}
                catch(Exception e){usb=new {speed="",port=0,intervalUs=0,hz=0,error=e.Message};}
            }
            string v0=versions[0],v1=versions[1],v2=versions[2];
            bool receiver=v0!=null,mouse=v2!=null;
            if(error.Length==0)
            {
                if(wired)error="Выбран кабель USB-C. Для проверки приёмника отсоедините кабель от мыши.";
                else if(!receiver)error="Не удалось подтвердить ответ приёмника. Проверьте подключение 2,4 ГГц.";
                else if(!mouse)error="Приёмник отвечает. Подвигайте мышью и повторите проверку.";
                else if(v1==null)error="Не удалось подтвердить вторую версию приёмника.";
                else if(leds.Any(x=>!x.HasValue))error="Не все три состояния индикатора подтверждены.";
            }
            return new {ok=error.Length==0,receiver,mouse,wired,v0,v1,v2,leds,error,usb};
        }
    }

    static byte[] Query(MouseHardware.ILink link,byte id,byte profile)
    {
        if(id>2 || link.Wired&&id!=2 || profile>3 || profile!=0&&id!=0)throw new InvalidOperationException();
        var q=profile==0?MouseHardware.Frame(0,0x81,16):MouseHardware.Frame(2,0x84,2,profile);
        q[3]=id;
        byte[] r;
        try{r=link.Exchange(q);}catch(IOException){return null;}
        if(r==null||r.Length!=65||r[0]!=0||r[1]!=0xA1||r[3]!=id||r[5]!=q[5]||r[6]!=q[6])return null;
        if(profile==0)return r[4]>=4&&r[4]<=16?r:null;
        return r[4]==2&&r[7]==profile&&r[8]<=1?r:null;
    }

    static string Version(MouseHardware.ILink link,byte id)
    {
        var r=Query(link,id,0);
        if(r==null||r.Skip(7).Take(4).All(x=>x==0)||r.Skip(7).Take(4).All(x=>x==255))return null;
        return string.Format(CultureInfo.InvariantCulture,"{0:D2}.{1:D2}.{2:D2}.{3:D2}",r[7],r[8],r[9],r[10]);
    }

    static bool? Led(MouseHardware.ILink link,byte profile)
    {
        var r=Query(link,0,profile);
        return r==null?(bool?)null:r[8]==1;
    }

    static void Check(bool value,string message="Неполные или противоречивые данные USB приёмника.")
    {
        if(!value)throw new IOException(message);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Device {public uint size;public Guid classGuid;public uint instance;public UIntPtr reserved;}
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr SetupDiGetClassDevs(IntPtr guid,string enumerator,IntPtr parent,uint flags);
    [DllImport("setupapi.dll",SetLastError=true)]
    static extern bool SetupDiEnumDeviceInfo(IntPtr list,uint index,ref Device info);
    [DllImport("setupapi.dll")]
    static extern bool SetupDiDestroyDeviceInfoList(IntPtr list);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool SetupDiGetDeviceRegistryProperty(IntPtr list,ref Device dev,uint property,out uint type,out uint value,uint size,out uint required);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
    static extern uint CM_Get_Device_ID(uint device,StringBuilder id,uint size,uint flags);
    [DllImport("cfgmgr32.dll")]
    static extern uint CM_Get_Parent(out uint parent,uint device,uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
    static extern uint CM_Get_Device_Interface_List_Size(out uint size,ref Guid cls,string id,uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
    static extern uint CM_Get_Device_Interface_List(ref Guid cls,string id,[Out] char[] paths,uint size,uint flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint mode,uint attrs,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle h,uint code,[In] byte[] input,int inSize,[Out] byte[] output,int outSize,out uint count,IntPtr overlapped);

    static string DeviceId(uint dev)
    {
        var id=new StringBuilder(512);
        Check(CM_Get_Device_ID(dev,id,(uint)id.Capacity,0)==0&&id.Length!=0,"Не удалось получить идентификатор USB.");
        return id.ToString();
    }

    internal static bool Matches(string id) =>
        id!=null&&id.StartsWith(@"USB\VID_373E&PID_0047\",StringComparison.OrdinalIgnoreCase)&&id.Length>@"USB\VID_373E&PID_0047\".Length;

    static string HubPath(out int port)
    {
        // USB enumerator, present devices only. Match the physical composite parent, never MI_xx.
        IntPtr list=SetupDiGetClassDevs(IntPtr.Zero,"USB",IntPtr.Zero,2|4);
        Check(list!=IntPtr.Zero&&list!=new IntPtr(-1),"Список устройств USB недоступен.");
        string hub=null;
        port=0;
        try
        {
            for(uint i=0;;i++)
            {
                var dev=new Device{size=(uint)Marshal.SizeOf(typeof(Device))};
                if(!SetupDiEnumDeviceInfo(list,i,ref dev))
                {
                    Check(Marshal.GetLastWin32Error()==259,"Перечисление устройств USB прервано.");
                    break;
                }
                if(!Matches(DeviceId(dev.instance)))continue;
                Check(hub==null,"Подключено несколько приёмников R5 Ultra.");
                uint kind,address,len,parent;
                Check(SetupDiGetDeviceRegistryProperty(list,ref dev,0x1C,out kind,out address,4,out len)
                    &&kind==4&&len==4&&address>=1&&address<=255,"Не удалось определить порт приёмника.");
                Check(CM_Get_Parent(out parent,dev.instance,0)==0,"Не найден родительский концентратор USB.");
                hub=DeviceId(parent);
                port=(int)address;
            }
        }
        finally{SetupDiDestroyDeviceInfoList(list);}
        Check(hub!=null,"USB-приёмник 373E:0047 не найден.");
        Guid cls=new Guid("f18a0e88-c30c-11d0-8815-00a0c906bed8");
        uint size;
        Check(CM_Get_Device_Interface_List_Size(out size,ref cls,hub,0)==0&&size>1&&size<=65536);
        var buffer=new char[size];
        Check(CM_Get_Device_Interface_List(ref cls,hub,buffer,size,0)==0);
        var paths=new string(buffer).Split(new[]{'\0'},StringSplitOptions.RemoveEmptyEntries);
        Check(paths.Length==1,"Не удалось однозначно определить концентратор USB.");
        return paths[0];
    }

    // These are the only hub requests: connection metadata and the active configuration.
    static byte[] Request(SafeFileHandle h,int port,int descriptorSize=0)
    {
        Check(port>=1&&port<=255&&(descriptorSize==0||descriptorSize>=9&&descriptorSize<=4096));
        var input=new byte[descriptorSize==0?4096:12+descriptorSize];
        input[0]=(byte)port;
        if(descriptorSize!=0)
        {
            input[4]=0x80;input[5]=6;input[7]=2; // GET_DESCRIPTOR, CONFIGURATION index 0
            input[10]=(byte)descriptorSize;input[11]=(byte)(descriptorSize>>8);
        }
        var result=new byte[input.Length];
        uint count;
        uint ioctl=(0x22u<<16)|((descriptorSize==0?274u:260u)<<2);
        if(!DeviceIoControl(h,ioctl,input,input.Length,result,result.Length,out count,IntPtr.Zero))
            throw new IOException("Не удалось прочитать параметры USB. Код Windows "+Marshal.GetLastWin32Error()+".");
        Check(count<=result.Length);
        if(descriptorSize==0)return result.Take((int)count).ToArray();
        Check(count==result.Length);
        return result.Skip(12).ToArray();
    }

    static object UsbStatus()
    {
        int port;
        string path=HubPath(out port);
        using(var h=CreateFile(path,0,3,IntPtr.Zero,3,0,IntPtr.Zero))
        {
            Check(!h.IsInvalid,"Нет доступа к параметрам USB-концентратора.");
            var info=Request(h,port);
            ValidateConnection(port,info);
            var first=Request(h,port,9);
            Check(first[0]==9&&first[1]==2&&first[5]==info[22]);
            var all=Request(h,port,BitConverter.ToUInt16(first,2));
            Check(all.Take(9).SequenceEqual(first));
            var final=Request(h,port);
            ValidateConnection(port,final);
            Check(info.Take(27).SequenceEqual(final.Take(27)),"Приёмник сменился во время проверки.");
            return ParseUsb(port,info,all);
        }
    }

    static void ValidateConnection(int port,byte[] d)
    {
        // USB_NODE_CONNECTION_INFORMATION_EX is a packed Windows USB structure.
        Check(port>=1&&port<=255&&d!=null&&d.Length>=35&&BitConverter.ToUInt32(d,0)==port&&
              d[4]==18&&d[5]==1&&BitConverter.ToUInt16(d,12)==0x373E&&BitConverter.ToUInt16(d,14)==0x0047&&
              d[22]!=0&&d[23]<=3&&d[24]==0&&BitConverter.ToUInt32(d,31)==1,
              "На выбранном порту не подтверждён приёмник R5 Ultra.");
    }

    internal static object ParseUsb(int port,byte[] info,byte[] config)
    {
        ValidateConnection(port,info);
        Check(config!=null&&config.Length>=9&&config.Length<=4096&&config[0]==9&&config[1]==2&&
              BitConverter.ToUInt16(config,2)==config.Length&&config[5]==info[22]);
        int speed=info[23],interval=0;
        var seen=new HashSet<byte>();
        bool mouse=false;
        int endpoints=0;
        for(int i=9;i<config.Length;)
        {
            Check(config.Length-i>=2);
            int len=config[i],type=config[i+1];
            Check(len>=2&&i+len<=config.Length);
            if(type==4)
            {
                Check(len>=9&&endpoints==0);
                if(config[i+3]==0)Check(seen.Add(config[i+2]));
                endpoints=config[i+4];
                mouse=config[i+3]==0&&config[i+5]==3&&config[i+7]==2;
            }
            else if(type==5)
            {
                Check(len>=7&&endpoints>0);
                endpoints--;
                if(mouse&&(config[i+2]&0x80)!=0&&(config[i+3]&3)==3)
                {
                    Check(interval==0&&(config[i+2]&15)!=0&&(BitConverter.ToUInt16(config,i+4)&2047)>0);
                    interval=config[i+6];
                    Check(interval>=1&&(speed<2||interval<=16));
                }
            }
            else Check(type!=2);
            i+=len;
        }
        Check(seen.Count==config[4]&&endpoints==0&&interval!=0,"Не подтверждён входной USB-интервал мыши.");
        int intervalUs=speed>=2?125<<(interval-1):1000*interval;
        return new {speed=new[]{"Low","Full","High","Super"}[speed],port,intervalUs,hz=1000000.0/intervalUs,error=""};
    }
}

**Note: This guide is outdated**

1: Download the latest mono by following [this guide](http://www.mono-project.com/download/stable/#download-lin-raspbian)  
2: Create the following files in desktop:  
Those scripts will restart MasterServer even if there's an error and after an update  

#### AutorunMS.sh  
```
#!/bin/bash
cd /home/pi/Desktop/MasterServer
while :
do
mono /home/pi/Desktop/MasterServer/MasterServer.exe
sleep 30s
done
```

#### AutorunMSNightly.sh
```
#!/bin/bash

cd /home/pi/Desktop/MasterServerNightly
while :
do
mono /home/pi/Desktop/MasterServerNightly/MasterServer.exe /nightly /p:8750 /g:8751
sleep 30s
done
```

3: Give them run permissions with   
`chmod +x /home/pi/Desktop/AutorunMSNightly.sh`  
`chmod +x /home/pi/Desktop/AutorunMS.sh`

4: Download Master server and drop them in a desktop folder called MasterServerNightly and another one called MasterServer  
5: Run the command `sudo nano /home/pi/.config/lxsession/LXDE-pi/autostart`  

Add the following bold lines and save:

@lxpanel --profile LXDE-p  
@pcmanfm --desktop --profile LXDE  i  
**@lxterminal -e /home/pi/Desktop/AutorunMS.sh**  
**@lxterminal -e /home/pi/Desktop/AutorunMSNightly.sh**  
@xscreensaver --splash  
point-rpi  

6: Now after reboot (`sudo reboot`) process will start

---

### If you need to setup a VNC:

1: Download X11VNC: `sudo apt-get install x11vnc`  
2: Edit the file /boot/config.txt with: `sudo nano /boot/config.txt`  
3: Write the following at the bottom. This will make VNC work in a good resolution.  

```
hdmi_force_hotplug=1
hdmi_ignore_edid=0xa5000080 	 
hdmi_group=2	 
hdmi_mode=34
```
Other video modes can be found [here](https://www.raspberrypi.org/documentation/configuration/config-txt/video.md)

4: Write the bold line into the autostart file:  

@lxpanel --profile LXDE-pi  
@pcmanfm --desktop --profile LXDE-pi  
**@x11vnc -forever -display :0 -ultrafilexfer -nopw**  
lxterminal -e /home/pi/Desktop/AutorunMS.sh  
lxterminal -e /home/pi/Desktop/AutorunMSNightly.sh  
@xscreensaver -no-splash  
@point-rpi  

#### WARNING: If you want to use VNC with a password add the parameter `-usepw` and remove the parameter `-nopw`

---
### If you also want to use windows remote dekstop:

0: `sudo apt-get update`  
1: Install XRDP `sudo apt-get install xrdp`  
2: Run `sudo nano /etc/xrdp/xrdp.ini`  
3: Create the following entry ABOVE the [Xorg] entry

```
[X11vnc]
name=X11vnc
lib=libvnc.so
ip=127.0.0.1
port=5900
username=na
password=ask
```

4: Now you can use windows remote desktop
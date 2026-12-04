### Introduction

Clients send **flight state updates** (throttle, trims, etc) and **position updates** at a interval specified in a server setting called 

```XML
<VesselUpdatesMsInterval>50</VesselUpdatesMsInterval>
<SecondaryVesselUpdatesMsInterval>150</SecondaryVesselUpdatesMsInterval>
```
Defined in the `Config/IntervalSettings.xml` file

Whenever there are vessels in load distance (less than 20km away) or someone spectates a vessel the `VesselUpdatesMsInterval` is used, otherwise we use the `SecondaryVesselUpdatesMsInterval` interval.

---

### Interpolation

If we just draw the vessel whenever we receive an update, you would see the other vessels jumping around at the rates specified above.

To solve this we use a technique called **interpolation**. What we do is basically store the updates we receive and replay them after some seconds. This way we can draw the vessel **between** the positions we've received on every frame and draw a smooth movement between them.

If you want to learn more about it here is an explaining [video](https://www.youtube.com/watch?v=6EwaW2iz4iA&t=120s) and some documents [here](http://www.gabrielgambetta.com/entity-interpolation.html) and [here](https://developer.valvesoftware.com/wiki/Source_Multiplayer_Networking#Entity_interpolation)

---

### Warping

Whenever a player warps, he will send it's position and you will just store them in your queue. Bear in mind that if he's very advanced in the future you may receive a lot of messages so your memory might end up leaking after several hours. Each packet is about 50 bytes
## Conditions

Dedicated servers are servers that are always online and open for the community.

For that reason, they should not be password protected. If they need to be, e.g. to ensure that new players have your mod set installed or are aware of server-specific rules, provide an URL to a website or Discord server or similar to contact you.

Dedicated servers should have a stable connection: either a static IP address or working DynDNS. Port forwarding should also be set up statically, or at least UPnP needs to be working reliably.

## Registering a dedicated server

Please follow these steps:

1. Make sure the server is up and running, and successfully registered with the [masterservers](./Master-server-status). Check that the IP address and port matches what you expect.
1. Do a pull request against [this file](../blob/master/MasterServersList/DedicatedServersList.txt) and write your server address and port (follow the style of the existing entries).
1. Once the masterservers are updated (1h aproximately) you will be listed as a dedicated server in the browser.

As a benefit, you can choose to have your own custom color or have the rainbow effect in the `DedicatedServerSettings.xml` file.

If you run a dedicated server it means that it must be available almost 24h. From time to time we do checks and will purge the ones that are offline.
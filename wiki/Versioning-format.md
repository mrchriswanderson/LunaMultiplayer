Currently we only use the first 3 numbers of a version

- Major
- Minor
- Build

Defined as: major.minor.build (for example: 1.3.55)

## Compatibility guidelines

Version compatibility is only checked at **major** and **minor** values.

| Version 1 |   Version 2   | Compatible |
|:---------:|:-------------:|:----------:|
|   1.1.3   |   1.1.**56**  |     YES    |
|   1.1.3   |   1.**2**.3   |     NO     |
|   1.1.3   |   **3**.1.3   |     NO     |

## Increasing the number

- Whenever there's a **massive** functionallity change you should increase the **major** number before doing the [github release](../releases)

- Whenever you create or update a network message (adding a new field for example) you **must** increase the **minor** number before doing the [github release](../releases)

You **must** increase the minor because a client and a server with different network packets fields will **not** synchronize correctly as their network definitions are not the same!

- Whenever there is a small change you must increase the **build** number before doing the [github release](../releases)

## Do not use the revision number

The revision number is the fourth number in a version (1.5.32.X)
The revision number is only specified in the before doing the [github release](../releases) text so we can track it on the appveyor but we don't care about it in the code.
# RG2 / RG6 Modbus TCP register map

As used by `RgRegisters` and `RgProtocol` in `Packages/com.onrobot.unity/Runtime/Grippers/RgProtocol.cs`.
Source: OnRobot user manual, "Modbus TCP" section for the RG2/RG6. The read side was verified against a live
Compute Box with an RG6; the write side follows the manual and was exercised on the same RG6.

Connection: Modbus TCP, port 502, **one client at a time**. Unit id **65** for an RG on the Quick Changer
(63 addresses the Compute Box itself).

## Write (function 6 or 16)

| Register | Name | Unit | Range (RG6 / RG2) |
|---|---|---|---|
| 0 | Target force | 0.1 N | 0-1200 / 0-400 |
| 1 | Target width | 0.1 mm | 0-1600 / 0-1100 |
| 2 | Control | - | `1` grip (width without fingertip offset), `8` stop, `16` grip (width with fingertip offset) |
| 1031 | Set fingertip offset | 0.1 mm | **never written by this package** |

A move writes registers 0 and 1 in one function-16 request, then register 2 with function 6.

## Read (function 3, one block 258..275)

| Register | Name | Unit |
|---|---|---|
| 258 | Fingertip offset | 0.1 mm, signed |
| 263 | Actual depth | 0.1 mm, signed |
| 264 | Actual relative depth | 0.1 mm, signed |
| 267 | Actual width, without fingertip offset | 0.1 mm |
| 268 | Status bits | see below |
| 275 | Actual width, with fingertip offset | 0.1 mm |

Status register 268:

| Bit | Mask | Meaning |
|---|---|---|
| 0 | 1 | Busy: a motion is in progress. **Grip commands are ignored while set.** |
| 1 | 2 | Grip detected |
| 2 | 4 | Safety switch 1 pushed |
| 3 | 8 | Safety circuit 1 triggered (latched) |
| 4 | 16 | Safety switch 2 pushed |
| 5 | 32 | Safety circuit 2 triggered (latched) |
| 6 | 64 | Safety error (latched) |

Latched safety conditions are cleared only by power-cycling the tool.

## Behaviour that follows from the map

- **Retarget while busy:** write stop (`8`), poll until busy clears (at most 1 s), then write the new target and grip.
- **Grip to the current width** never raises busy, so a motion that shows no busy within 0.3 s is judged on the
  final width.
- **Maximum width with fingertip offset** is the model maximum minus twice the offset.

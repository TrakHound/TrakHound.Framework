# HMI

For operator screens and machine status. It follows ideas from ISA-101 (high-performance HMI): the screen is mostly gray, and color is kept for abnormal states, so a warning (amber) or an alarm (red) stands out at a glance. Running and idle are shades of gray, because normal isn't something to look at. Offline (lost communication) is purple, so it isn't mistaken for a normal state.

It follows ISA-101's ideas; it doesn't claim to meet the standard.

Sets every `--th-*` color for Light and Dark.

#ifndef RAZER_USB_H
#define RAZER_USB_H

#include <stdint.h>
#include <stdbool.h>

#ifdef __cplusplus
extern "C" {
#endif

// Finds connected Razer Pro Click V2 (Wired USB-C preferred over 2.4GHz Wireless)
// and executes a 90-byte Razer Feature Report transaction via IOUSBDeviceInterface
// control endpoint 0 (zero TCC Input Monitoring permission needed), with IOHIDDevice fallback.
// Returns 1 on valid response (resp90 populated), 0 on failure/not found, -1 if link asleep (status 0x04).
int razer_mac_transact(
    uint16_t *out_pid,
    const uint8_t req90[90],
    uint8_t resp90[90],
    int max_retries
);

// Checks if a Razer Pro Click V2 USB/2.4GHz device is physically plugged in.
// Prefers Wired USB-C (0x00D0 / 0x00C7) over Wireless (0x00D1 / 0x00C8).
// Returns matched PID, or 0 if not plugged in.
uint16_t razer_mac_find_usb_pid(void);

// Queries IORegistry for an actively connected Razer Pro Click V2 over Bluetooth LE.
// Returns 1 if connected via Bluetooth (writes 0..100 or -1 to out_percent, 0/1 to out_is_vertical), 0 otherwise.
int razer_mac_query_ble_status(int *out_percent, int *out_is_vertical);

#ifdef __cplusplus
}
#endif

#endif // RAZER_USB_H

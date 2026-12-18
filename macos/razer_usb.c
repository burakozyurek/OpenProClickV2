#include "razer_usb.h"

#include <string.h>
#include <unistd.h>
#include <CoreFoundation/CoreFoundation.h>
#include <IOKit/IOKitLib.h>
#include <IOKit/IOCFPlugIn.h>
#include <IOKit/usb/IOUSBLib.h>
#include <IOKit/hid/IOHIDLib.h>

#define RAZER_VID 0x1532

static bool is_supported_pid(int p) { return p == 0x00D0 || p == 0x00D1 || p == 0x00C7 || p == 0x00C8; }
static bool is_wired_pid(int p) { return p == 0x00D0 || p == 0x00C7; }

static int cf_to_int(CFTypeRef ref, int *out_val) {
    if (!ref) return 0;
    int ok = (CFGetTypeID(ref) == CFNumberGetTypeID() && CFNumberGetValue((CFNumberRef)ref, kCFNumberIntType, out_val));
    CFRelease(ref);
    return ok;
}

static int get_int_prop(io_registry_entry_t e, CFStringRef key, int *out_val) {
    return cf_to_int(IORegistryEntryCreateCFProperty(e, key, kCFAllocatorDefault, 0), out_val);
}

static int search_int_prop(io_registry_entry_t e, CFStringRef key, int *out_val) {
    CFTypeRef ref = IORegistryEntrySearchCFProperty(e, kIOServicePlane, key, kCFAllocatorDefault, kIORegistryIterateRecursively);
    if (!ref) ref = IORegistryEntrySearchCFProperty(e, kIOServicePlane, key, kCFAllocatorDefault, kIORegistryIterateRecursively | kIORegistryIterateParents);
    return cf_to_int(ref, out_val);
}

static CFAbsoluteTime g_stalled_wired_until = 0;

static void find_usb_services(io_service_t *out_wired, uint16_t *out_wired_pid, io_service_t *out_wireless, uint16_t *out_wireless_pid) {
    *out_wired = *out_wireless = IO_OBJECT_NULL;
    *out_wired_pid = *out_wireless_pid = 0;
    const char *classes[2] = { kIOUSBDeviceClassName, "IOUSBHostDevice" };

    for (int c = 0; c < 2; c++) {
        CFMutableDictionaryRef match = IOServiceMatching(classes[c]);
        io_iterator_t iter = IO_OBJECT_NULL;
        if (!match || IOServiceGetMatchingServices((mach_port_t)0, match, &iter) != kIOReturnSuccess) continue;

        io_service_t svc;
        while ((svc = IOIteratorNext(iter)) != IO_OBJECT_NULL) {
            int vid = 0, pid = 0;
            if (get_int_prop(svc, CFSTR("idVendor"), &vid) && get_int_prop(svc, CFSTR("idProduct"), &pid) &&
                vid == RAZER_VID && is_supported_pid(pid)) {
                if (is_wired_pid(pid) && *out_wired == IO_OBJECT_NULL) {
                    *out_wired = svc; *out_wired_pid = (uint16_t)pid; continue;
                }
                if (!is_wired_pid(pid) && *out_wireless == IO_OBJECT_NULL) {
                    *out_wireless = svc; *out_wireless_pid = (uint16_t)pid; continue;
                }
            }
            IOObjectRelease(svc);
        }
        IOObjectRelease(iter);
        if (*out_wired != IO_OBJECT_NULL || *out_wireless != IO_OBJECT_NULL) break;
    }
}

uint16_t razer_mac_find_usb_pid(void) {
    io_service_t wd = IO_OBJECT_NULL, wl = IO_OBJECT_NULL;
    uint16_t wd_pid = 0, wl_pid = 0;
    find_usb_services(&wd, &wd_pid, &wl, &wl_pid);
    if (wd != IO_OBJECT_NULL) IOObjectRelease(wd);
    if (wl != IO_OBJECT_NULL) IOObjectRelease(wl);
    bool wired_ok = wd_pid != 0 && CFAbsoluteTimeGetCurrent() >= g_stalled_wired_until;
    return wl_pid != 0 ? wl_pid : (wired_ok ? wd_pid : (wd_pid != 0 ? wd_pid : 0));
}

static int validate_response(const uint8_t req90[90], const uint8_t resp90[90]) {
    if (resp90[1] != req90[1] || resp90[6] != req90[6] || resp90[7] != req90[7]) return 0;
    if (resp90[0] == 0x04) return -1;
    if (resp90[0] != 0x02) return 0;
    uint8_t crc = 0;
    for (int i = 2; i < 88; i++) crc ^= resp90[i];
    return resp90[88] == crc ? 1 : 0;
}

static kern_return_t usb_hid_report(IOUSBDeviceInterface **dev, bool is_get, uint8_t *buf, UInt32 *len_done) {
    IOUSBDevRequest req;
    memset(&req, 0, sizeof(req));
    req.bmRequestType = USBmakebmRequestType(is_get ? kUSBIn : kUSBOut, kUSBClass, kUSBInterface);
    req.bRequest = is_get ? 0x01 : 0x09;
    req.wValue = 0x0300;
    req.wIndex = 0x0000;
    req.wLength = 90;
    req.pData = buf;
    kern_return_t kr = (*dev)->DeviceRequest(dev, &req);
    if (len_done) *len_done = req.wLenDone;
    return kr;
}

static int transact_via_iousb(io_service_t service, const uint8_t req90[90], uint8_t resp90[90], int max_retries) {
    IOCFPlugInInterface **plugIn = NULL;
    SInt32 score = 0;
    if (IOCreatePlugInInterfaceForService(service, kIOUSBDeviceUserClientTypeID, kIOCFPlugInInterfaceID, &plugIn, &score) != kIOReturnSuccess || !plugIn)
        return 0;

    IOUSBDeviceInterface **dev = NULL;
    HRESULT hr = (*plugIn)->QueryInterface(plugIn, CFUUIDGetUUIDBytes(kIOUSBDeviceInterfaceID), (LPVOID *)&dev);
    (*plugIn)->Release(plugIn);
    if (hr != 0 || !dev) return 0;

    bool opened = ((*dev)->USBDeviceOpen(dev) == kIOReturnSuccess);
    int result = 0;
    uint8_t send_buf[90];

    for (int attempt = 0; attempt < max_retries; attempt++) {
        memcpy(send_buf, req90, 90);
        CFAbsoluteTime t0 = CFAbsoluteTimeGetCurrent();
        if (usb_hid_report(dev, false, send_buf, NULL) != kIOReturnSuccess) {
            if (CFAbsoluteTimeGetCurrent() - t0 >= 0.4) break;
            usleep(35000); continue;
        }
        usleep(65000);
        memset(resp90, 0, 90);
        UInt32 done = 0;
        t0 = CFAbsoluteTimeGetCurrent();
        if (usb_hid_report(dev, true, resp90, &done) != kIOReturnSuccess || done < 90) {
            if (CFAbsoluteTimeGetCurrent() - t0 >= 0.4) break;
            usleep(35000); continue;
        }
        int v = validate_response(req90, resp90);
        if (v != 0) { result = v; break; }
        usleep(45000);
    }

    if (opened) (*dev)->USBDeviceClose(dev);
    (*dev)->Release(dev);
    return result;
}

static int transact_via_iohid_fallback(uint16_t *out_pid, const uint8_t req90[90], uint8_t resp90[90], int max_retries) {
    IOHIDManagerRef mgr = IOHIDManagerCreate(kCFAllocatorDefault, kIOHIDOptionsTypeNone);
    if (!mgr) return 0;

    int vid = RAZER_VID, result = 0;
    CFNumberRef vidNum = CFNumberCreate(kCFAllocatorDefault, kCFNumberIntType, &vid);
    const void *k[1] = { CFSTR(kIOHIDVendorIDKey) }, *v[1] = { vidNum };
    CFDictionaryRef match = CFDictionaryCreate(kCFAllocatorDefault, k, v, 1, &kCFTypeDictionaryKeyCallBacks, &kCFTypeDictionaryValueCallBacks);
    CFRelease(vidNum);
    IOHIDManagerSetDeviceMatching(mgr, match);
    CFRelease(match);
    IOHIDManagerOpen(mgr, kIOHIDOptionsTypeNone);

    CFSetRef devSet = IOHIDManagerCopyDevices(mgr);
    IOHIDDeviceRef *devs = NULL;
    CFIndex count = devSet ? CFSetGetCount(devSet) : 0;
    if (count <= 0) goto cleanup;

    devs = (IOHIDDeviceRef *)calloc((size_t)count, sizeof(IOHIDDeviceRef));
    CFSetGetValues(devSet, (const void **)devs);

    for (int pass = 0; pass < 2 && result == 0; pass++) {
        bool want_wireless = (pass == 0);
        for (CFIndex i = 0; i < count; i++) {
            int pid = 0, feat = 0;
            CFNumberRef pr = (CFNumberRef)IOHIDDeviceGetProperty(devs[i], CFSTR(kIOHIDProductIDKey));
            CFNumberRef fr = (CFNumberRef)IOHIDDeviceGetProperty(devs[i], CFSTR(kIOHIDMaxFeatureReportSizeKey));
            if (pr) CFNumberGetValue(pr, kCFNumberIntType, &pid);
            if (fr) CFNumberGetValue(fr, kCFNumberIntType, &feat);
            if (!is_supported_pid(pid) || feat < 90) continue;
            if (want_wireless ? is_wired_pid(pid) : !is_wired_pid(pid)) continue;
            if (is_wired_pid(pid) && CFAbsoluteTimeGetCurrent() < g_stalled_wired_until) continue;

            int feat_len = feat >= 91 ? 91 : 90;
            int tries = is_wired_pid(pid) ? 1 : max_retries;
            if (IOHIDDeviceOpen(devs[i], kIOHIDOptionsTypeNone) != kIOReturnSuccess) continue;
            uint8_t send_buf[91], recv_buf[91];
            for (int attempt = 0; attempt < tries; attempt++) {
                memset(send_buf, 0, sizeof(send_buf));
                memcpy(send_buf + (feat_len == 91 ? 1 : 0), req90, 90);
                if (IOHIDDeviceSetReport(devs[i], kIOHIDReportTypeFeature, 0, send_buf, feat_len) != kIOReturnSuccess) break;
                usleep(65000);
                memset(recv_buf, 0, sizeof(recv_buf));
                CFIndex rlen = feat_len;
                if (IOHIDDeviceGetReport(devs[i], kIOHIDReportTypeFeature, 0, recv_buf, &rlen) != kIOReturnSuccess || rlen < 90) break;
                memcpy(resp90, recv_buf + ((rlen >= 91 && feat_len == 91) ? 1 : 0), 90);
                int vr = validate_response(req90, resp90);
                if (vr != 0) { *out_pid = (uint16_t)pid; result = vr; break; }
                usleep(45000);
            }
            IOHIDDeviceClose(devs[i], kIOHIDOptionsTypeNone);
            if (is_wired_pid(pid) && result == 0) g_stalled_wired_until = CFAbsoluteTimeGetCurrent() + 30.0;
            if (result != 0) {
                if (!is_wired_pid(pid) && req90[6] == 0x07 && req90[7] == 0x80 && resp90[9] == 0 && CFAbsoluteTimeGetCurrent() >= g_stalled_wired_until) {
                    result = 0; // Wireless receiver idle; check if wired USB-C is actively responding in pass 1
                }
                break;
            }
        }
    }

cleanup:
    free(devs);
    if (devSet) CFRelease(devSet);
    IOHIDManagerClose(mgr, kIOHIDOptionsTypeNone);
    CFRelease(mgr);
    return result;
}

int razer_mac_transact(uint16_t *out_pid, const uint8_t req90[90], uint8_t resp90[90], int max_retries) {
    if (!out_pid || !req90 || !resp90) return 0;
    if (max_retries < 1) max_retries = 1;

    io_service_t wired_svc = IO_OBJECT_NULL, wireless_svc = IO_OBJECT_NULL;
    uint16_t wired_pid = 0, wireless_pid = 0;
    find_usb_services(&wired_svc, &wired_pid, &wireless_svc, &wireless_pid);

    int res = 0;
    uint8_t wl_resp[90];
    int wl_res = 0;
    if (wireless_svc != IO_OBJECT_NULL) {
        wl_res = transact_via_iousb(wireless_svc, req90, wl_resp, max_retries);
        if (wl_res != 0 && !(wired_svc != IO_OBJECT_NULL && CFAbsoluteTimeGetCurrent() >= g_stalled_wired_until && req90[6] == 0x07 && req90[7] == 0x80 && wl_resp[9] == 0)) {
            memcpy(resp90, wl_resp, 90);
            *out_pid = wireless_pid;
            res = wl_res;
        }
    }
    if (res == 0 && wired_svc != IO_OBJECT_NULL && CFAbsoluteTimeGetCurrent() >= g_stalled_wired_until) {
        res = transact_via_iousb(wired_svc, req90, resp90, 1);
        if (res != 0) {
            g_stalled_wired_until = 0;
            *out_pid = wired_pid;
        } else {
            g_stalled_wired_until = CFAbsoluteTimeGetCurrent() + 30.0;
        }
    }
    if (res == 0 && wl_res != 0) {
        memcpy(resp90, wl_resp, 90);
        *out_pid = wireless_pid;
        res = wl_res;
    }
    if (wired_svc != IO_OBJECT_NULL) IOObjectRelease(wired_svc);
    if (wireless_svc != IO_OBJECT_NULL) IOObjectRelease(wireless_svc);
    if (res != 0) return res;
    return transact_via_iohid_fallback(out_pid, req90, resp90, max_retries);
}

static bool cfstr_contains_ci(CFTypeRef ref, const char *needle) {
    if (!ref || !needle || CFGetTypeID(ref) != CFStringGetTypeID()) return false;
    CFStringRef n = CFStringCreateWithCString(kCFAllocatorDefault, needle, kCFStringEncodingUTF8);
    if (!n) return false;
    bool hit = CFStringFind((CFStringRef)ref, n, kCFCompareCaseInsensitive).location != kCFNotFound;
    CFRelease(n);
    return hit;
}

int razer_mac_query_ble_status(int *out_percent, int *out_is_vertical) {
    if (out_percent) *out_percent = -1;
    if (out_is_vertical) *out_is_vertical = 0;

    const char *classes[3] = { "AppleDeviceManagementHIDEventService", "IOHIDDevice", "IOBluetoothHIDDriver" };
    int found_ble = 0, best_bat = -1, is_vert = 0;

    for (int c = 0; c < 3; c++) {
        CFMutableDictionaryRef match = IOServiceMatching(classes[c]);
        io_iterator_t iter = IO_OBJECT_NULL;
        if (!match || IOServiceGetMatchingServices((mach_port_t)0, match, &iter) != kIOReturnSuccess) continue;

        io_service_t entry;
        while ((entry = IOIteratorNext(iter)) != IO_OBJECT_NULL) {
            CFTypeRef prodRef = IORegistryEntrySearchCFProperty(entry, kIOServicePlane, CFSTR("Product"), kCFAllocatorDefault, kIORegistryIterateParents);
            CFTypeRef transRef = IORegistryEntrySearchCFProperty(entry, kIOServicePlane, CFSTR("Transport"), kCFAllocatorDefault, kIORegistryIterateParents);
            bool match_bt = cfstr_contains_ci(transRef, "Bluetooth");
            bool match_prod = cfstr_contains_ci(prodRef, "Pro Click") || cfstr_contains_ci(prodRef, "PCV2");
            int vid = 0;
            if (!match_prod && match_bt && search_int_prop(entry, CFSTR("VendorID"), &vid) && (vid == 0x068E || vid == RAZER_VID))
                match_prod = true;

            if (match_prod && match_bt) {
                found_ble = 1;
                if (cfstr_contains_ci(prodRef, "Vertical")) is_vert = 1;
                int bat = -1;
                if ((get_int_prop(entry, CFSTR("BatteryPercent"), &bat) || search_int_prop(entry, CFSTR("BatteryPercent"), &bat)) &&
                    bat >= 0 && bat <= 100 && bat > best_bat)
                    best_bat = bat;
            }
            if (prodRef) CFRelease(prodRef);
            if (transRef) CFRelease(transRef);
            IOObjectRelease(entry);
        }
        IOObjectRelease(iter);
    }

    if (!found_ble) return 0;
    if (out_percent) *out_percent = best_bat;
    if (out_is_vertical) *out_is_vertical = is_vert;
    return 1;
}

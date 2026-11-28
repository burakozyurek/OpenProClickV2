#include "razer_usb.h"

#include <string.h>
#include <unistd.h>
#include <CoreFoundation/CoreFoundation.h>
#include <IOKit/IOKitLib.h>
#include <IOKit/IOCFPlugIn.h>
#include <IOKit/usb/IOUSBLib.h>
#include <IOKit/hid/IOHIDLib.h>

#define RAZER_VID 0x1532

static bool is_supported_pid(int pid) {
    return pid == 0x00D0 || pid == 0x00D1 || pid == 0x00C7 || pid == 0x00C8;
}

static bool is_wired_pid(int pid) {
    return pid == 0x00D0 || pid == 0x00C7;
}

static int get_int_property(io_registry_entry_t entry, CFStringRef key, int *out_val) {
    CFTypeRef ref = IORegistryEntryCreateCFProperty(entry, key, kCFAllocatorDefault, 0);
    if (!ref) return 0;
    int ok = 0;
    if (CFGetTypeID(ref) == CFNumberGetTypeID()) {
        int val = 0;
        if (CFNumberGetValue((CFNumberRef)ref, kCFNumberIntType, &val)) {
            *out_val = val;
            ok = 1;
        }
    }
    CFRelease(ref);
    return ok;
}

static int search_int_property_recursive(io_registry_entry_t entry, CFStringRef key, int *out_val) {
    CFTypeRef ref = IORegistryEntrySearchCFProperty(
        entry,
        kIOServicePlane,
        key,
        kCFAllocatorDefault,
        kIORegistryIterateRecursively
    );
    if (!ref) {
        ref = IORegistryEntrySearchCFProperty(
            entry,
            kIOServicePlane,
            key,
            kCFAllocatorDefault,
            kIORegistryIterateRecursively | kIORegistryIterateParents
        );
    }
    if (!ref) return 0;
    int ok = 0;
    if (CFGetTypeID(ref) == CFNumberGetTypeID()) {
        int val = 0;
        if (CFNumberGetValue((CFNumberRef)ref, kCFNumberIntType, &val)) {
            *out_val = val;
            ok = 1;
        }
    }
    CFRelease(ref);
    return ok;
}

static io_service_t find_best_usb_service(uint16_t *out_pid) {
    *out_pid = 0;
    const char *classes[2] = { kIOUSBDeviceClassName, "IOUSBHostDevice" };
    io_service_t wireless_service = IO_OBJECT_NULL;
    uint16_t wireless_pid = 0;

    for (int c = 0; c < 2; c++) {
        CFMutableDictionaryRef matching = IOServiceMatching(classes[c]);
        if (!matching) continue;

        io_iterator_t iter = IO_OBJECT_NULL;
        if (IOServiceGetMatchingServices((mach_port_t)0, matching, &iter) != kIOReturnSuccess) {
            continue;
        }

        io_service_t service;
        while ((service = IOIteratorNext(iter)) != IO_OBJECT_NULL) {
            int vid = 0, pid = 0;
            if (get_int_property(service, CFSTR("idVendor"), &vid) &&
                get_int_property(service, CFSTR("idProduct"), &pid) &&
                vid == RAZER_VID && is_supported_pid(pid)) {
                if (is_wired_pid(pid)) {
                    if (wireless_service != IO_OBJECT_NULL) {
                        IOObjectRelease(wireless_service);
                    }
                    IOObjectRelease(iter);
                    *out_pid = (uint16_t)pid;
                    return service;
                }
                if (wireless_service == IO_OBJECT_NULL) {
                    wireless_service = service;
                    wireless_pid = (uint16_t)pid;
                    continue; // keep reference
                }
            }
            IOObjectRelease(service);
        }
        IOObjectRelease(iter);

        if (wireless_service != IO_OBJECT_NULL) {
            *out_pid = wireless_pid;
            return wireless_service;
        }
    }

    return IO_OBJECT_NULL;
}

uint16_t razer_mac_find_usb_pid(void) {
    uint16_t pid = 0;
    io_service_t svc = find_best_usb_service(&pid);
    if (svc != IO_OBJECT_NULL) {
        IOObjectRelease(svc);
    }
    return pid;
}

static int validate_response(const uint8_t req90[90], const uint8_t resp90[90]) {
    uint8_t status = resp90[0];
    if (resp90[1] == req90[1] && resp90[6] == req90[6] && resp90[7] == req90[7]) {
        if (status == 0x02) {
            uint8_t crc = 0;
            for (int i = 2; i < 88; i++) {
                crc ^= resp90[i];
            }
            if (resp90[88] == crc) {
                return 1;
            }
        } else if (status == 0x04) {
            return -1; // Wireless link asleep
        }
    }
    return 0;
}

static int transact_via_iousb(io_service_t service, const uint8_t req90[90], uint8_t resp90[90], int max_retries) {
    IOCFPlugInInterface **plugIn = NULL;
    SInt32 score = 0;
    kern_return_t kr = IOCreatePlugInInterfaceForService(
        service,
        kIOUSBDeviceUserClientTypeID,
        kIOCFPlugInInterfaceID,
        &plugIn,
        &score
    );
    if (kr != kIOReturnSuccess || !plugIn) {
        return 0;
    }

    IOUSBDeviceInterface **dev = NULL;
    HRESULT hr = (*plugIn)->QueryInterface(
        plugIn,
        CFUUIDGetUUIDBytes(kIOUSBDeviceInterfaceID),
        (LPVOID *)&dev
    );
    (*plugIn)->Release(plugIn);

    if (hr != 0 || !dev) {
        return 0;
    }

    bool opened = ((*dev)->USBDeviceOpen(dev) == kIOReturnSuccess);
    int result = 0;

    uint8_t send_buf[90];
    for (int attempt = 0; attempt < max_retries; attempt++) {
        memcpy(send_buf, req90, 90);

        IOUSBDevRequest set_req;
        memset(&set_req, 0, sizeof(set_req));
        set_req.bmRequestType = USBmakebmRequestType(kUSBOut, kUSBClass, kUSBInterface); // 0x21
        set_req.bRequest = 0x09;      // HID SET_REPORT
        set_req.wValue = 0x0300;      // Feature (0x03) | Report ID 0 (0x00)
        set_req.wIndex = 0x0000;      // USB Interface 0 (MI_00)
        set_req.wLength = 90;
        set_req.pData = send_buf;

        if ((*dev)->DeviceRequest(dev, &set_req) != kIOReturnSuccess) {
            usleep(40000);
            continue;
        }

        usleep(75000);

        memset(resp90, 0, 90);
        IOUSBDevRequest get_req;
        memset(&get_req, 0, sizeof(get_req));
        get_req.bmRequestType = USBmakebmRequestType(kUSBIn, kUSBClass, kUSBInterface); // 0xA1
        get_req.bRequest = 0x01;      // HID GET_REPORT
        get_req.wValue = 0x0300;      // Feature (0x03) | Report ID 0 (0x00)
        get_req.wIndex = 0x0000;      // USB Interface 0 (MI_00)
        get_req.wLength = 90;
        get_req.pData = resp90;

        if ((*dev)->DeviceRequest(dev, &get_req) != kIOReturnSuccess || get_req.wLenDone < 90) {
            usleep(40000);
            continue;
        }

        int v = validate_response(req90, resp90);
        if (v != 0) {
            result = v;
            break;
        }
        usleep(50000);
    }

    if (opened) {
        (*dev)->USBDeviceClose(dev);
    }
    (*dev)->Release(dev);
    return result;
}

static int transact_via_iohid_fallback(uint16_t *out_pid, const uint8_t req90[90], uint8_t resp90[90], int max_retries) {
    IOHIDManagerRef mgr = IOHIDManagerCreate(kCFAllocatorDefault, kIOHIDOptionsTypeNone);
    if (!mgr) return 0;

    int vid = RAZER_VID;
    CFNumberRef vidNum = CFNumberCreate(kCFAllocatorDefault, kCFNumberIntType, &vid);
    const void *keys[1] = { CFSTR(kIOHIDVendorIDKey) };
    const void *vals[1] = { vidNum };
    CFDictionaryRef match = CFDictionaryCreate(kCFAllocatorDefault, keys, vals, 1, &kCFTypeDictionaryKeyCallBacks, &kCFTypeDictionaryValueCallBacks);
    CFRelease(vidNum);

    IOHIDManagerSetDeviceMatching(mgr, match);
    CFRelease(match);
    IOHIDManagerOpen(mgr, kIOHIDOptionsTypeNone);

    CFSetRef devSet = IOHIDManagerCopyDevices(mgr);
    if (!devSet) {
        IOHIDManagerClose(mgr, kIOHIDOptionsTypeNone);
        CFRelease(mgr);
        return 0;
    }

    CFIndex count = CFSetGetCount(devSet);
    if (count <= 0) {
        CFRelease(devSet);
        IOHIDManagerClose(mgr, kIOHIDOptionsTypeNone);
        CFRelease(mgr);
        return 0;
    }

    IOHIDDeviceRef *devs = (IOHIDDeviceRef *)calloc((size_t)count, sizeof(IOHIDDeviceRef));
    CFSetGetValues(devSet, (const void **)devs);

    IOHIDDeviceRef chosen = NULL;
    int chosen_pid = 0;
    int chosen_feat_len = 90;

    for (CFIndex i = 0; i < count; i++) {
        IOHIDDeviceRef d = devs[i];
        CFNumberRef pidRef = (CFNumberRef)IOHIDDeviceGetProperty(d, CFSTR(kIOHIDProductIDKey));
        CFNumberRef featRef = (CFNumberRef)IOHIDDeviceGetProperty(d, CFSTR(kIOHIDMaxFeatureReportSizeKey));
        int pid = 0, feat = 0;
        if (pidRef) CFNumberGetValue(pidRef, kCFNumberIntType, &pid);
        if (featRef) CFNumberGetValue(featRef, kCFNumberIntType, &feat);
        if (!is_supported_pid(pid) || feat < 90) continue;

        if (is_wired_pid(pid)) {
            chosen = d;
            chosen_pid = pid;
            chosen_feat_len = feat >= 91 ? 91 : 90;
            break;
        }
        if (!chosen) {
            chosen = d;
            chosen_pid = pid;
            chosen_feat_len = feat >= 91 ? 91 : 90;
        }
    }

    int result = 0;
    if (chosen && IOHIDDeviceOpen(chosen, kIOHIDOptionsTypeNone) == kIOReturnSuccess) {
        *out_pid = (uint16_t)chosen_pid;
        uint8_t send_buf[91];
        uint8_t recv_buf[91];

        for (int attempt = 0; attempt < max_retries; attempt++) {
            memset(send_buf, 0, sizeof(send_buf));
            if (chosen_feat_len == 91) {
                memcpy(send_buf + 1, req90, 90);
            } else {
                memcpy(send_buf, req90, 90);
            }

            if (IOHIDDeviceSetReport(chosen, kIOHIDReportTypeFeature, 0, send_buf, chosen_feat_len) != kIOReturnSuccess) {
                usleep(40000);
                continue;
            }
            usleep(75000);

            memset(recv_buf, 0, sizeof(recv_buf));
            CFIndex rlen = chosen_feat_len;
            if (IOHIDDeviceGetReport(chosen, kIOHIDReportTypeFeature, 0, recv_buf, &rlen) != kIOReturnSuccess || rlen < 90) {
                usleep(40000);
                continue;
            }

            if (rlen >= 91 && chosen_feat_len == 91) {
                memcpy(resp90, recv_buf + 1, 90);
            } else {
                memcpy(resp90, recv_buf, 90);
            }

            int v = validate_response(req90, resp90);
            if (v != 0) {
                result = v;
                break;
            }
            usleep(50000);
        }
        IOHIDDeviceClose(chosen, kIOHIDOptionsTypeNone);
    }

    free(devs);
    CFRelease(devSet);
    IOHIDManagerClose(mgr, kIOHIDOptionsTypeNone);
    CFRelease(mgr);
    return result;
}

int razer_mac_transact(
    uint16_t *out_pid,
    const uint8_t req90[90],
    uint8_t resp90[90],
    int max_retries
) {
    if (!out_pid || !req90 || !resp90) return 0;
    if (max_retries < 1) max_retries = 1;

    uint16_t usb_pid = 0;
    io_service_t svc = find_best_usb_service(&usb_pid);
    if (svc != IO_OBJECT_NULL) {
        *out_pid = usb_pid;
        int res = transact_via_iousb(svc, req90, resp90, max_retries);
        IOObjectRelease(svc);
        if (res != 0) {
            return res;
        }
    }

    return transact_via_iohid_fallback(out_pid, req90, resp90, max_retries);
}

static bool cfstring_contains_ci(CFStringRef str, const char *needle) {
    if (!str || !needle) return false;
    CFStringRef n = CFStringCreateWithCString(kCFAllocatorDefault, needle, kCFStringEncodingUTF8);
    if (!n) return false;
    CFRange r = CFStringFind(str, n, kCFCompareCaseInsensitive);
    CFRelease(n);
    return r.location != kCFNotFound;
}

int razer_mac_query_ble_status(int *out_percent, int *out_is_vertical) {
    if (out_percent) *out_percent = -1;
    if (out_is_vertical) *out_is_vertical = 0;

    const char *classes[3] = { "AppleDeviceManagementHIDEventService", "IOHIDDevice", "IOBluetoothHIDDriver" };
    int found_ble = 0;
    int best_bat = -1;
    int is_vert = 0;

    for (int c = 0; c < 3; c++) {
        CFMutableDictionaryRef matching = IOServiceMatching(classes[c]);
        if (!matching) continue;

        io_iterator_t iter = IO_OBJECT_NULL;
        if (IOServiceGetMatchingServices((mach_port_t)0, matching, &iter) != kIOReturnSuccess) {
            continue;
        }

        io_service_t entry;
        while ((entry = IOIteratorNext(iter)) != IO_OBJECT_NULL) {
            CFTypeRef prodRef = IORegistryEntrySearchCFProperty(
                entry, kIOServicePlane, CFSTR("Product"), kCFAllocatorDefault, kIORegistryIterateParents
            );
            CFTypeRef transRef = IORegistryEntrySearchCFProperty(
                entry, kIOServicePlane, CFSTR("Transport"), kCFAllocatorDefault, kIORegistryIterateParents
            );

            bool match_prod = (prodRef && CFGetTypeID(prodRef) == CFStringGetTypeID() &&
                               (cfstring_contains_ci((CFStringRef)prodRef, "Pro Click") ||
                                cfstring_contains_ci((CFStringRef)prodRef, "PCV2")));
            bool match_bt = (transRef && CFGetTypeID(transRef) == CFStringGetTypeID() &&
                             cfstring_contains_ci((CFStringRef)transRef, "Bluetooth"));

            int vid = 0;
            if (!match_prod && match_bt &&
                search_int_property_recursive(entry, CFSTR("VendorID"), &vid) &&
                (vid == 0x068E || vid == RAZER_VID)) {
                match_prod = true;
            }

            if (match_prod && match_bt) {
                found_ble = 1;
                if (cfstring_contains_ci((CFStringRef)prodRef, "Vertical")) {
                    is_vert = 1;
                }
                int bat = -1;
                if (get_int_property(entry, CFSTR("BatteryPercent"), &bat) ||
                    search_int_property_recursive(entry, CFSTR("BatteryPercent"), &bat)) {
                    if (bat >= 0 && bat <= 100 && bat > best_bat) {
                        best_bat = bat;
                    }
                }
            }

            if (prodRef) CFRelease(prodRef);
            if (transRef) CFRelease(transRef);
            IOObjectRelease(entry);
        }
        IOObjectRelease(iter);
    }

    if (found_ble) {
        if (out_percent) *out_percent = best_bat;
        if (out_is_vertical) *out_is_vertical = is_vert;
        return 1;
    }
    return 0;
}

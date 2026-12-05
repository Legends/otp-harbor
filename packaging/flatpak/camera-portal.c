#include <gio/gio.h>
#include <gio/gunixfdlist.h>
#include <gst/app/gstappsink.h>
#include <stdio.h>
#include <unistd.h>

#define PORTAL "org.freedesktop.portal.Desktop"
#define PORTAL_PATH "/org/freedesktop/portal/desktop"
#define CAMERA "org.freedesktop.portal.Camera"
#define REQUEST "org.freedesktop.portal.Request"
#define MAX_FRAME_BYTES (4 * 1024 * 1024)

enum { READY, DENIED, NO_CAMERA, UNAVAILABLE, UNEXPECTED };

typedef struct {
    GMainLoop *loop;
    guint32 response;
} AccessRequest;

static void on_response(GDBusConnection *connection, const gchar *sender,
                        const gchar *path, const gchar *interface, const gchar *signal,
                        GVariant *parameters, gpointer data)
{
    AccessRequest *request = data;
    (void) connection; (void) sender; (void) path; (void) interface; (void) signal;
    g_variant_get_child(parameters, 0, "u", &request->response);
    g_main_loop_quit(request->loop);
}

static gboolean on_timeout(gpointer data)
{
    g_main_loop_quit(data);
    return G_SOURCE_CONTINUE;
}

static gboolean get_camera_present(GDBusConnection *bus, gboolean *present)
{
    g_autoptr(GVariant) reply = g_dbus_connection_call_sync(bus, PORTAL, PORTAL_PATH,
        "org.freedesktop.DBus.Properties", "Get", g_variant_new("(ss)", CAMERA, "IsCameraPresent"),
        G_VARIANT_TYPE("(v)"), G_DBUS_CALL_FLAGS_NONE, 5000, NULL, NULL);
    if (!reply)
        return FALSE;

    g_autoptr(GVariant) value = NULL;
    g_variant_get(reply, "(v)", &value);
    if (!g_variant_is_of_type(value, G_VARIANT_TYPE_BOOLEAN))
        return FALSE;
    *present = g_variant_get_boolean(value);
    return TRUE;
}

static int request_access(GDBusConnection *bus)
{
    g_autofree gchar *token = g_uuid_string_random();
    g_strdelimit(token, "-", '_');
    g_autofree gchar *sender = g_strdup(g_dbus_connection_get_unique_name(bus) + 1);
    g_strdelimit(sender, ".", '_');
    g_autofree gchar *request_path = g_strconcat(PORTAL_PATH, "/request/", sender, "/", token, NULL);
    g_autoptr(GMainLoop) loop = g_main_loop_new(NULL, FALSE);
    AccessRequest request = { loop, G_MAXUINT32 };
    guint subscription = g_dbus_connection_signal_subscribe(bus, PORTAL, REQUEST, "Response",
        request_path, NULL, G_DBUS_SIGNAL_FLAGS_NONE, on_response, &request, NULL);

    GVariantBuilder options;
    g_variant_builder_init(&options, G_VARIANT_TYPE_VARDICT);
    g_variant_builder_add(&options, "{sv}", "handle_token", g_variant_new_string(token));
    g_autoptr(GError) error = NULL;
    g_autoptr(GVariant) reply = g_dbus_connection_call_sync(bus, PORTAL, PORTAL_PATH, CAMERA,
        "AccessCamera", g_variant_new("(a{sv})", &options), G_VARIANT_TYPE("(o)"),
        G_DBUS_CALL_FLAGS_NONE, 5000, NULL, &error);
    if (!reply) {
        g_dbus_connection_signal_unsubscribe(bus, subscription);
        g_autofree gchar *remote = g_dbus_error_get_remote_error(error);
        return g_strcmp0(remote, "org.freedesktop.portal.Error.NotAllowed") == 0 ? DENIED : UNAVAILABLE;
    }

    const gchar *returned_path;
    g_variant_get(reply, "(&o)", &returned_path);
    if (g_str_equal(returned_path, request_path)) {
        guint timeout = g_timeout_add_seconds(60, on_timeout, loop);
        g_main_loop_run(loop);
        g_source_remove(timeout);
    }
    g_dbus_connection_signal_unsubscribe(bus, subscription);
    if (request.response == G_MAXUINT32) {
        g_autoptr(GVariant) closed = g_dbus_connection_call_sync(bus, PORTAL, returned_path, REQUEST,
            "Close", NULL, NULL, G_DBUS_CALL_FLAGS_NONE, 1000, NULL, NULL);
        return UNAVAILABLE;
    }
    return request.response == 0 ? READY : DENIED;
}

static int open_remote(GDBusConnection *bus)
{
    GVariantBuilder options;
    g_variant_builder_init(&options, G_VARIANT_TYPE_VARDICT);
    g_autoptr(GUnixFDList) fds = NULL;
    g_autoptr(GVariant) reply = g_dbus_connection_call_with_unix_fd_list_sync(bus, PORTAL, PORTAL_PATH,
        CAMERA, "OpenPipeWireRemote", g_variant_new("(a{sv})", &options), G_VARIANT_TYPE("(h)"),
        G_DBUS_CALL_FLAGS_NONE, 5000, NULL, &fds, NULL, NULL);
    if (!reply || !fds)
        return -1;

    gint32 handle;
    g_variant_get(reply, "(h)", &handle);
    return g_unix_fd_list_get(fds, handle, NULL);
}

static gboolean send_status(int status)
{
    return fputc(status, stdout) != EOF && fflush(stdout) == 0;
}

static gboolean send_frame(GstSample *sample)
{
    GstBuffer *buffer = gst_sample_get_buffer(sample);
    GstMapInfo map;
    if (!gst_buffer_map(buffer, &map, GST_MAP_READ))
        return FALSE;
    gboolean sent = FALSE;
    if (map.size > 0 && map.size <= MAX_FRAME_BYTES) {
        guint32 size = GUINT32_TO_LE((guint32) map.size);
        sent = fwrite(&size, sizeof size, 1, stdout) == 1 &&
               fwrite(map.data, 1, map.size, stdout) == map.size && fflush(stdout) == 0;
    }
    gst_buffer_unmap(buffer, &map);
    return sent;
}

static void stream_frames(GstElement *source)
{
    g_autoptr(GError) error = NULL;
    g_autoptr(GstElement) pipeline = gst_parse_launch(
        "decodebin name=decoder ! videoconvert ! videoscale ! video/x-raw,format=RGB,width=640,height=480 "
        "! pngenc ! appsink name=frames max-buffers=1 drop=true sync=false", &error);
    if (!pipeline || error) {
        gst_object_unref(source);
        send_status(UNAVAILABLE);
        return;
    }
    gst_bin_add(GST_BIN(pipeline), source);
    g_autoptr(GstElement) decoder = gst_bin_get_by_name(GST_BIN(pipeline), "decoder");
    g_autoptr(GstElement) sink = gst_bin_get_by_name(GST_BIN(pipeline), "frames");
    if (!sink || !decoder || !gst_element_link(source, decoder) ||
        gst_element_set_state(pipeline, GST_STATE_PLAYING) == GST_STATE_CHANGE_FAILURE) {
        send_status(UNAVAILABLE);
        gst_element_set_state(pipeline, GST_STATE_NULL);
        return;
    }

    GstSample *sample = gst_app_sink_try_pull_sample(GST_APP_SINK(sink), 6 * GST_SECOND);
    if (sample) {
        gboolean connected = send_status(READY);
        while (sample) {
            connected = connected && send_frame(sample);
            gst_sample_unref(sample);
            sample = connected ? gst_app_sink_try_pull_sample(GST_APP_SINK(sink), 2 * GST_SECOND) : NULL;
        }
    } else {
        send_status(NO_CAMERA);
    }
    gst_element_set_state(pipeline, GST_STATE_NULL);
}

static void capture_frames(int fd)
{
    g_autoptr(GstDeviceProvider) provider = gst_device_provider_factory_get_by_name("pipewiredeviceprovider");
    if (!provider) {
        send_status(UNAVAILABLE);
        return;
    }
    g_object_set(provider, "fd", fd, NULL);
    /* Keep a single PipeWire core alive while the source uses the portal socket. */
    if (!gst_device_provider_start(provider)) {
        send_status(UNAVAILABLE);
        return;
    }
    GList *devices = gst_device_provider_get_devices(provider);
    GstElement *source = NULL;
    for (GList *item = devices; item && !source; item = item->next) {
        GstDevice *device = GST_DEVICE(item->data);
        if (gst_device_has_classes(device, "Video/Source"))
            source = gst_device_create_element(device, NULL);
    }
    g_list_free_full(devices, gst_object_unref);
    if (source) {
        /* WirePlumber uses the media properties to find an authorized video target. */
        g_autoptr(GstStructure) properties = gst_structure_new("props",
            "media.type", G_TYPE_STRING, "Video",
            "media.category", G_TYPE_STRING, "Capture",
            "media.role", G_TYPE_STRING, "Camera", NULL);
        g_object_set(source, "stream-properties", properties, NULL);
        stream_frames(source);
    } else {
        send_status(NO_CAMERA);
    }
    gst_device_provider_stop(provider);
}

int main(void)
{
    g_autoptr(GDBusConnection) bus = g_bus_get_sync(G_BUS_TYPE_SESSION, NULL, NULL);
    gboolean present = FALSE;
    if (!bus || !get_camera_present(bus, &present)) {
        send_status(UNAVAILABLE);
        return 0;
    }
    if (!present) {
        send_status(NO_CAMERA);
        return 0;
    }

    int status = request_access(bus);
    if (status != READY) {
        send_status(status);
        return 0;
    }
    int fd = open_remote(bus);
    if (fd < 0 || !gst_init_check(NULL, NULL, NULL)) {
        send_status(UNAVAILABLE);
        if (fd >= 0)
            close(fd);
        return 0;
    }
    capture_frames(fd);
    close(fd);
    return 0;
}

/*
 * The GPU version of the test core: it asks for an OpenGL 3.3 core context (RETRO_ENVIRONMENT_SET_HW_RENDER) and
 * draws with it, like the N64, PlayStation 2, GameCube and Wii cores do. Dark blue with a moving bar, white while any
 * button is held, so the delay test works the same way.
 */
#include <stdint.h>
#include <string.h>

#include "libretro.h"

#define WIDTH 320
#define HEIGHT 240

typedef void (*clear_color_t)(float, float, float, float);
typedef void (*clear_t)(unsigned);
typedef void (*bind_framebuffer_t)(unsigned, unsigned);
typedef void (*viewport_t)(int, int, int, int);
typedef void (*enable_t)(unsigned);
typedef void (*scissor_t)(int, int, int, int);

#define GL_FRAMEBUFFER 0x8D40
#define GL_COLOR_BUFFER_BIT 0x4000
#define GL_DEPTH_BUFFER_BIT 0x0100
#define GL_SCISSOR_TEST 0x0C11

static retro_environment_t environ_cb;
static retro_video_refresh_t video_cb;
static retro_audio_sample_batch_t audio_batch_cb;
static retro_input_poll_t input_poll_cb;
static retro_input_state_t input_state_cb;
static struct retro_hw_render_callback hw;
static clear_color_t glClearColor_;
static clear_t glClear_;
static bind_framebuffer_t glBindFramebuffer_;
static viewport_t glViewport_;
static enable_t glEnable_;
static enable_t glDisable_;
static scissor_t glScissor_;
static uint64_t frame;
static int16_t silence[800 * 2];

static void context_reset(void) {
    glClearColor_ = (clear_color_t)hw.get_proc_address("glClearColor");
    glClear_ = (clear_t)hw.get_proc_address("glClear");
    glBindFramebuffer_ = (bind_framebuffer_t)hw.get_proc_address("glBindFramebuffer");
    glViewport_ = (viewport_t)hw.get_proc_address("glViewport");
    glEnable_ = (enable_t)hw.get_proc_address("glEnable");
    glDisable_ = (enable_t)hw.get_proc_address("glDisable");
    glScissor_ = (scissor_t)hw.get_proc_address("glScissor");
}

static void context_destroy(void) {}

RETRO_API void retro_set_environment(retro_environment_t cb) {
    bool no_game = true;
    environ_cb = cb;
    cb(RETRO_ENVIRONMENT_SET_SUPPORT_NO_GAME, &no_game);
}
RETRO_API void retro_set_video_refresh(retro_video_refresh_t cb) { video_cb = cb; }
RETRO_API void retro_set_audio_sample(retro_audio_sample_t cb) { (void)cb; }
RETRO_API void retro_set_audio_sample_batch(retro_audio_sample_batch_t cb) { audio_batch_cb = cb; }
RETRO_API void retro_set_input_poll(retro_input_poll_t cb) { input_poll_cb = cb; }
RETRO_API void retro_set_input_state(retro_input_state_t cb) { input_state_cb = cb; }
RETRO_API void retro_init(void) { frame = 0; }
RETRO_API void retro_deinit(void) {}
RETRO_API unsigned retro_api_version(void) { return RETRO_API_VERSION; }

RETRO_API void retro_get_system_info(struct retro_system_info *info) {
    memset(info, 0, sizeof(*info));
    info->library_name = "Cinnabarr GL test core";
    info->library_version = "1";
    info->valid_extensions = "test|bin";
}

RETRO_API void retro_get_system_av_info(struct retro_system_av_info *info) {
    memset(info, 0, sizeof(*info));
    info->geometry.base_width = WIDTH;
    info->geometry.base_height = HEIGHT;
    info->geometry.max_width = WIDTH;
    info->geometry.max_height = HEIGHT;
    info->geometry.aspect_ratio = 4.0f / 3.0f;
    info->timing.fps = 60.0;
    info->timing.sample_rate = 48000.0;
}

RETRO_API void retro_set_controller_port_device(unsigned port, unsigned device) { (void)port; (void)device; }
RETRO_API void retro_reset(void) { frame = 0; }

RETRO_API void retro_run(void) {
    int pressed;
    int bar = (int)(frame * 4 % WIDTH);

    input_poll_cb();
    pressed = input_state_cb(0, RETRO_DEVICE_JOYPAD, 0, RETRO_DEVICE_ID_JOYPAD_MASK) != 0;

    glBindFramebuffer_(GL_FRAMEBUFFER, (unsigned)hw.get_current_framebuffer());
    glViewport_(0, 0, WIDTH, HEIGHT);
    glDisable_(GL_SCISSOR_TEST);
    if (pressed) {
        glClearColor_(1.0f, 1.0f, 1.0f, 1.0f);
    } else {
        glClearColor_(0.0625f, 0.125f, 0.375f, 1.0f);
    }
    glClear_(GL_COLOR_BUFFER_BIT | GL_DEPTH_BUFFER_BIT);

    /* The moving bar, in the bottom quarter (OpenGL's y runs up). */
    glEnable_(GL_SCISSOR_TEST);
    glScissor_(bar, 0, 16, HEIGHT / 4);
    glClearColor_(0.89f, 0.26f, 0.2f, 1.0f);
    glClear_(GL_COLOR_BUFFER_BIT);
    glDisable_(GL_SCISSOR_TEST);

    video_cb(RETRO_HW_FRAME_BUFFER_VALID, WIDTH, HEIGHT, 0);
    audio_batch_cb(silence, 800);
    frame++;
}

RETRO_API size_t retro_serialize_size(void) { return sizeof(frame); }
RETRO_API bool retro_serialize(void *data, size_t size) {
    if (size < sizeof(frame)) {
        return false;
    }
    memcpy(data, &frame, sizeof(frame));
    return true;
}
RETRO_API bool retro_unserialize(const void *data, size_t size) {
    if (size < sizeof(frame)) {
        return false;
    }
    memcpy(&frame, data, sizeof(frame));
    return true;
}
RETRO_API void retro_cheat_reset(void) {}
RETRO_API void retro_cheat_set(unsigned index, bool enabled, const char *code) { (void)index; (void)enabled; (void)code; }

RETRO_API bool retro_load_game(const struct retro_game_info *game) {
    enum retro_pixel_format format = RETRO_PIXEL_FORMAT_XRGB8888;
    (void)game;
    if (!environ_cb(RETRO_ENVIRONMENT_SET_PIXEL_FORMAT, &format)) {
        return false;
    }
    memset(&hw, 0, sizeof(hw));
    hw.context_type = RETRO_HW_CONTEXT_OPENGL_CORE;
    hw.version_major = 3;
    hw.version_minor = 3;
    hw.depth = true;
    hw.stencil = true;
    hw.bottom_left_origin = true;
    hw.context_reset = context_reset;
    hw.context_destroy = context_destroy;
    return environ_cb(RETRO_ENVIRONMENT_SET_HW_RENDER, &hw);
}
RETRO_API bool retro_load_game_special(unsigned type, const struct retro_game_info *info, size_t num) {
    (void)type; (void)info; (void)num;
    return false;
}
RETRO_API void retro_unload_game(void) {}
RETRO_API unsigned retro_get_region(void) { return RETRO_REGION_NTSC; }
RETRO_API void *retro_get_memory_data(unsigned id) { (void)id; return NULL; }
RETRO_API size_t retro_get_memory_size(unsigned id) { (void)id; return 0; }

// A headless OpenGL / OpenGL ES context (EGL, no display or window) for libretro cores that draw with the GPU:
// N64, PlayStation (hardware renderer), PlayStation 2, GameCube and Wii. On an NVIDIA server this is the GPU; on a
// machine without one, Mesa's software renderer (llvmpipe) works too, slowly.
#pragma once

#include <cstdint>
#include <string>
#include <vector>

#include "libretro.h"

namespace cplay {

class GlContext {
public:
    GlContext() = default;
    ~GlContext();
    GlContext(const GlContext &) = delete;
    GlContext &operator=(const GlContext &) = delete;

    // Creates the context the core asked for (and makes it current on this thread). False with a reason on failure.
    bool create(retro_hw_context_type type, unsigned major, unsigned minor, bool depth, bool stencil, std::string &error);

    bool makeCurrent();
    void release();

    // The frame buffer the core draws into, at least width x height.
    bool createFramebuffer(unsigned width, unsigned height, std::string &error);
    unsigned framebuffer() const { return fbo_; }

    // Reads width x height pixels as RGBA, top row first.
    bool read(unsigned width, unsigned height, bool bottomLeftOrigin, std::vector<uint8_t> &rgba);

    static retro_proc_address_t proc(const char *name);

    const std::string &description() const { return description_; }

private:
    void *display_ = nullptr; // EGLDisplay
    void *surface_ = nullptr; // EGLSurface
    void *context_ = nullptr; // EGLContext
    bool depth_ = false;
    bool stencil_ = false;
    unsigned fbo_ = 0;
    unsigned texture_ = 0;
    unsigned depthBuffer_ = 0;
    unsigned fbWidth_ = 0;
    unsigned fbHeight_ = 0;
    std::vector<uint8_t> row_;
    std::string description_;
};

} // namespace cplay

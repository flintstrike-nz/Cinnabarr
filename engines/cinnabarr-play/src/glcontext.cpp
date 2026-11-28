#include "glcontext.h"

#include <cstdio>
#include <cstring>

#include <EGL/egl.h>
#include <EGL/eglext.h>

namespace cplay {

namespace {

// The few GL calls this file makes, loaded through EGL so only libEGL is linked.
using GLuint = unsigned int;
using GLint = int;
using GLenum = unsigned int;
using GLsizei = int;

constexpr GLenum GL_FRAMEBUFFER = 0x8D40;
constexpr GLenum GL_RENDERBUFFER = 0x8D41;
constexpr GLenum GL_COLOR_ATTACHMENT0 = 0x8CE0;
constexpr GLenum GL_DEPTH_ATTACHMENT = 0x8D00;
constexpr GLenum GL_DEPTH_STENCIL_ATTACHMENT = 0x821A;
constexpr GLenum GL_DEPTH24_STENCIL8 = 0x88F0;
constexpr GLenum GL_DEPTH_COMPONENT16 = 0x81A5;
constexpr GLenum GL_FRAMEBUFFER_COMPLETE = 0x8CD5;
constexpr GLenum GL_TEXTURE_2D = 0x0DE1;
constexpr GLenum GL_RGBA = 0x1908;
constexpr GLenum GL_RGBA8 = 0x8058;
constexpr GLenum GL_UNSIGNED_BYTE = 0x1401;
constexpr GLenum GL_PACK_ALIGNMENT = 0x0D05;
constexpr GLenum GL_TEXTURE_MIN_FILTER = 0x2801;
constexpr GLenum GL_TEXTURE_MAG_FILTER = 0x2800;
constexpr GLint GL_NEAREST = 0x2600;
constexpr GLenum GL_RENDERER = 0x1F01;
constexpr GLenum GL_VERSION = 0x1F02;

struct Gl {
    void (*GenFramebuffers)(GLsizei, GLuint *);
    void (*DeleteFramebuffers)(GLsizei, const GLuint *);
    void (*BindFramebuffer)(GLenum, GLuint);
    void (*FramebufferTexture2D)(GLenum, GLenum, GLenum, GLuint, GLint);
    void (*FramebufferRenderbuffer)(GLenum, GLenum, GLenum, GLuint);
    GLenum (*CheckFramebufferStatus)(GLenum);
    void (*GenTextures)(GLsizei, GLuint *);
    void (*DeleteTextures)(GLsizei, const GLuint *);
    void (*BindTexture)(GLenum, GLuint);
    void (*TexImage2D)(GLenum, GLint, GLint, GLsizei, GLsizei, GLint, GLenum, GLenum, const void *);
    void (*TexParameteri)(GLenum, GLenum, GLint);
    void (*GenRenderbuffers)(GLsizei, GLuint *);
    void (*DeleteRenderbuffers)(GLsizei, const GLuint *);
    void (*BindRenderbuffer)(GLenum, GLuint);
    void (*RenderbufferStorage)(GLenum, GLenum, GLsizei, GLsizei);
    void (*PixelStorei)(GLenum, GLint);
    void (*ReadPixels)(GLint, GLint, GLsizei, GLsizei, GLenum, GLenum, void *);
    const unsigned char *(*GetString)(GLenum);
};

Gl g_gl{};

template <typename T> bool load(T &target, const char *name) {
    target = reinterpret_cast<T>(eglGetProcAddress(name));
    return target != nullptr;
}

bool loadGl() {
    return load(g_gl.GenFramebuffers, "glGenFramebuffers") && load(g_gl.DeleteFramebuffers, "glDeleteFramebuffers") &&
           load(g_gl.BindFramebuffer, "glBindFramebuffer") && load(g_gl.FramebufferTexture2D, "glFramebufferTexture2D") &&
           load(g_gl.FramebufferRenderbuffer, "glFramebufferRenderbuffer") &&
           load(g_gl.CheckFramebufferStatus, "glCheckFramebufferStatus") && load(g_gl.GenTextures, "glGenTextures") &&
           load(g_gl.DeleteTextures, "glDeleteTextures") && load(g_gl.BindTexture, "glBindTexture") &&
           load(g_gl.TexImage2D, "glTexImage2D") && load(g_gl.TexParameteri, "glTexParameteri") &&
           load(g_gl.GenRenderbuffers, "glGenRenderbuffers") && load(g_gl.DeleteRenderbuffers, "glDeleteRenderbuffers") &&
           load(g_gl.BindRenderbuffer, "glBindRenderbuffer") && load(g_gl.RenderbufferStorage, "glRenderbufferStorage") &&
           load(g_gl.PixelStorei, "glPixelStorei") && load(g_gl.ReadPixels, "glReadPixels") && load(g_gl.GetString, "glGetString");
}

bool hasExtension(const char *list, const char *name) {
    if (!list) {
        return false;
    }
    size_t length = std::strlen(name);
    for (const char *p = list; (p = std::strstr(p, name)) != nullptr; p += length) {
        if ((p == list || p[-1] == ' ') && (p[length] == ' ' || p[length] == '\0')) {
            return true;
        }
    }
    return false;
}

// A display without a window system: a GPU device (how NVIDIA runs headless), else Mesa's surfaceless platform,
// else the default display.
EGLDisplay openDisplay(std::string &which) {
    const char *clientExtensions = eglQueryString(EGL_NO_DISPLAY, EGL_EXTENSIONS);
    auto getPlatformDisplay = reinterpret_cast<PFNEGLGETPLATFORMDISPLAYEXTPROC>(eglGetProcAddress("eglGetPlatformDisplayEXT"));

    if (getPlatformDisplay && hasExtension(clientExtensions, "EGL_EXT_platform_device")) {
        auto queryDevices = reinterpret_cast<PFNEGLQUERYDEVICESEXTPROC>(eglGetProcAddress("eglQueryDevicesEXT"));
        EGLDeviceEXT devices[8];
        EGLint count = 0;
        if (queryDevices && queryDevices(8, devices, &count)) {
            for (EGLint i = 0; i < count; i++) {
                EGLDisplay display = getPlatformDisplay(EGL_PLATFORM_DEVICE_EXT, devices[i], nullptr);
                if (display != EGL_NO_DISPLAY && eglInitialize(display, nullptr, nullptr)) {
                    which = "device " + std::to_string(i);
                    return display;
                }
            }
        }
    }
    if (getPlatformDisplay && hasExtension(clientExtensions, "EGL_MESA_platform_surfaceless")) {
        EGLDisplay display = getPlatformDisplay(EGL_PLATFORM_SURFACELESS_MESA, EGL_DEFAULT_DISPLAY, nullptr);
        if (display != EGL_NO_DISPLAY && eglInitialize(display, nullptr, nullptr)) {
            which = "surfaceless";
            return display;
        }
    }
    EGLDisplay display = eglGetDisplay(EGL_DEFAULT_DISPLAY);
    if (display != EGL_NO_DISPLAY && eglInitialize(display, nullptr, nullptr)) {
        which = "default";
        return display;
    }
    return EGL_NO_DISPLAY;
}

} // namespace

GlContext::~GlContext() {
    if (display_) {
        if (context_ && makeCurrent()) {
            if (fbo_) {
                g_gl.DeleteFramebuffers(1, &fbo_);
            }
            if (texture_) {
                g_gl.DeleteTextures(1, &texture_);
            }
            if (depthBuffer_) {
                g_gl.DeleteRenderbuffers(1, &depthBuffer_);
            }
        }
        eglMakeCurrent(display_, EGL_NO_SURFACE, EGL_NO_SURFACE, EGL_NO_CONTEXT);
        if (context_) {
            eglDestroyContext(display_, context_);
        }
        if (surface_) {
            eglDestroySurface(display_, surface_);
        }
        eglTerminate(display_);
    }
}

bool GlContext::create(retro_hw_context_type type, unsigned major, unsigned minor, bool depth, bool stencil, std::string &error) {
    depth_ = depth;
    stencil_ = stencil;

    bool gles = type == RETRO_HW_CONTEXT_OPENGLES2 || type == RETRO_HW_CONTEXT_OPENGLES3 || type == RETRO_HW_CONTEXT_OPENGLES_VERSION;
    if (!gles && type != RETRO_HW_CONTEXT_OPENGL && type != RETRO_HW_CONTEXT_OPENGL_CORE) {
        error = "only OpenGL and OpenGL ES cores are supported";
        return false;
    }

    std::string which;
    display_ = openDisplay(which);
    if (!display_) {
        error = "no EGL display (is a GPU driver, or Mesa, installed?)";
        return false;
    }
    if (!eglBindAPI(gles ? EGL_OPENGL_ES_API : EGL_OPENGL_API)) {
        error = gles ? "EGL has no OpenGL ES" : "EGL has no desktop OpenGL";
        return false;
    }

    EGLint renderable = gles ? (type == RETRO_HW_CONTEXT_OPENGLES2 && major < 3 ? EGL_OPENGL_ES2_BIT : EGL_OPENGL_ES3_BIT) : EGL_OPENGL_BIT;
    bool surfaceless = hasExtension(eglQueryString(display_, EGL_EXTENSIONS), "EGL_KHR_surfaceless_context");

    EGLConfig config = nullptr;
    EGLint found = 0;
    for (int attempt = 0; attempt < 2 && found == 0; attempt++) {
        // First with pbuffer support (a 16x16 surface keeps every driver happy), then without when surfaceless works.
        EGLint attributes[] = {EGL_SURFACE_TYPE, attempt == 0 ? EGL_PBUFFER_BIT : 0, EGL_RENDERABLE_TYPE, renderable,
                               EGL_RED_SIZE, 8, EGL_GREEN_SIZE, 8, EGL_BLUE_SIZE, 8, EGL_ALPHA_SIZE, 8, EGL_NONE};
        if (attempt == 1 && !surfaceless) {
            break;
        }
        eglChooseConfig(display_, attributes, &config, 1, &found);
        if (found && attempt == 0) {
            EGLint pbuffer[] = {EGL_WIDTH, 16, EGL_HEIGHT, 16, EGL_NONE};
            surface_ = eglCreatePbufferSurface(display_, config, pbuffer);
        }
    }
    if (!found) {
        error = "no EGL config for the requested API";
        return false;
    }

    std::vector<EGLint> attributes;
    if (gles) {
        attributes = {EGL_CONTEXT_MAJOR_VERSION, static_cast<EGLint>(major ? major : (type == RETRO_HW_CONTEXT_OPENGLES2 ? 2 : 3)),
                      EGL_CONTEXT_MINOR_VERSION, static_cast<EGLint>(minor)};
    } else if (type == RETRO_HW_CONTEXT_OPENGL_CORE) {
        attributes = {EGL_CONTEXT_MAJOR_VERSION, static_cast<EGLint>(major ? major : 3), EGL_CONTEXT_MINOR_VERSION,
                      static_cast<EGLint>(major ? minor : 3), EGL_CONTEXT_OPENGL_PROFILE_MASK,
                      EGL_CONTEXT_OPENGL_CORE_PROFILE_BIT};
    } else if (major) {
        attributes = {EGL_CONTEXT_MAJOR_VERSION, static_cast<EGLint>(major), EGL_CONTEXT_MINOR_VERSION, static_cast<EGLint>(minor),
                      EGL_CONTEXT_OPENGL_PROFILE_MASK, EGL_CONTEXT_OPENGL_COMPATIBILITY_PROFILE_BIT};
    }
    attributes.push_back(EGL_NONE);

    context_ = eglCreateContext(display_, config, EGL_NO_CONTEXT, attributes.data());
    if (!context_) {
        error = "the driver refused an OpenGL " + std::string(gles ? "ES " : "") + std::to_string(major) + "." + std::to_string(minor) + " context";
        return false;
    }
    if (!makeCurrent()) {
        error = "could not make the context current";
        return false;
    }
    if (!loadGl()) {
        error = "the driver lacks frame buffer objects";
        return false;
    }

    const char *renderer = reinterpret_cast<const char *>(g_gl.GetString(GL_RENDERER));
    const char *version = reinterpret_cast<const char *>(g_gl.GetString(GL_VERSION));
    description_ = std::string(renderer ? renderer : "?") + ", " + (version ? version : "?") + " (EGL " + which + ")";
    std::fprintf(stderr, "gpu: %s\n", description_.c_str());
    return true;
}

bool GlContext::makeCurrent() {
    return display_ && context_ && eglMakeCurrent(display_, surface_, surface_, context_);
}

void GlContext::release() {
    if (display_) {
        eglMakeCurrent(display_, EGL_NO_SURFACE, EGL_NO_SURFACE, EGL_NO_CONTEXT);
    }
}

bool GlContext::createFramebuffer(unsigned width, unsigned height, std::string &error) {
    fbWidth_ = width;
    fbHeight_ = height;
    g_gl.GenTextures(1, &texture_);
    g_gl.BindTexture(GL_TEXTURE_2D, texture_);
    g_gl.TexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_NEAREST);
    g_gl.TexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_NEAREST);
    g_gl.TexImage2D(GL_TEXTURE_2D, 0, GL_RGBA8, static_cast<GLsizei>(width), static_cast<GLsizei>(height), 0, GL_RGBA, GL_UNSIGNED_BYTE, nullptr);

    g_gl.GenFramebuffers(1, &fbo_);
    g_gl.BindFramebuffer(GL_FRAMEBUFFER, fbo_);
    g_gl.FramebufferTexture2D(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_TEXTURE_2D, texture_, 0);

    if (depth_ || stencil_) {
        g_gl.GenRenderbuffers(1, &depthBuffer_);
        g_gl.BindRenderbuffer(GL_RENDERBUFFER, depthBuffer_);
        g_gl.RenderbufferStorage(GL_RENDERBUFFER, stencil_ ? GL_DEPTH24_STENCIL8 : GL_DEPTH_COMPONENT16, static_cast<GLsizei>(width),
                                 static_cast<GLsizei>(height));
        g_gl.FramebufferRenderbuffer(GL_FRAMEBUFFER, stencil_ ? GL_DEPTH_STENCIL_ATTACHMENT : GL_DEPTH_ATTACHMENT, GL_RENDERBUFFER,
                                     depthBuffer_);
    }

    if (g_gl.CheckFramebufferStatus(GL_FRAMEBUFFER) != GL_FRAMEBUFFER_COMPLETE) {
        error = "the frame buffer is incomplete";
        return false;
    }
    g_gl.BindTexture(GL_TEXTURE_2D, 0);
    return true;
}

bool GlContext::read(unsigned width, unsigned height, bool bottomLeftOrigin, std::vector<uint8_t> &rgba) {
    if (!fbo_ || width == 0 || height == 0 || width > fbWidth_ || height > fbHeight_) {
        return false;
    }
    size_t pitch = static_cast<size_t>(width) * 4;
    rgba.resize(pitch * height);
    g_gl.BindFramebuffer(GL_FRAMEBUFFER, fbo_);
    g_gl.PixelStorei(GL_PACK_ALIGNMENT, 4);
    g_gl.ReadPixels(0, 0, static_cast<GLsizei>(width), static_cast<GLsizei>(height), GL_RGBA, GL_UNSIGNED_BYTE, rgba.data());

    if (bottomLeftOrigin) {
        // OpenGL's first row is the bottom one.
        row_.resize(pitch);
        for (unsigned top = 0, bottom = height - 1; top < bottom; top++, bottom--) {
            std::memcpy(row_.data(), rgba.data() + top * pitch, pitch);
            std::memcpy(rgba.data() + top * pitch, rgba.data() + bottom * pitch, pitch);
            std::memcpy(rgba.data() + bottom * pitch, row_.data(), pitch);
        }
    }
    return true;
}

retro_proc_address_t GlContext::proc(const char *name) { return reinterpret_cast<retro_proc_address_t>(eglGetProcAddress(name)); }

} // namespace cplay

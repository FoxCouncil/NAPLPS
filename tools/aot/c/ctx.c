/* ctx.c - smoke test for the stateful naplps_ctx_* API.
 *
 * Usage: ctx <file.nap>
 *
 * Appends the file in two chunks split mid-stream, flushes, steps every command, verifies
 * the framebuffer lights up, paints a fill_rect cell block and a stroke_rect hairline
 * (command_count checked against the returned totals), draws a field-text run, checks
 * the text pen (position and field size after a character, NULL outputs, bad handle,
 * an unestablished context), stores a pixel rectangle that overhangs the top-left
 * corner with put_pixels (the part on the canvas lands, argument errors and a bad
 * handle are refused), and resets. Exit 0 on success.
 *
 * Build (macOS):
 *   cc ctx.c -I ../include ../publish/NAPLPS.dylib -Wl,-rpath,$(pwd)/../publish -o ctx
 */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "naplps.h"

int main(int argc, char** argv) {
    if (argc < 2) { fprintf(stderr, "usage: %s <file.nap>\n", argv[0]); return 2; }

    unsigned char ver[64];
    naplps_version(ver, sizeof ver);
    printf("lib version: %s\n", ver);

    FILE* f = fopen(argv[1], "rb");
    if (!f) { perror("open"); return 1; }
    fseek(f, 0, SEEK_END);
    long n = ftell(f);
    fseek(f, 0, SEEK_SET);
    uint8_t* buf = malloc(n);
    fread(buf, 1, n, f);
    fclose(f);

    NaplpsCtx ctx = naplps_ctx_create(640, 480, NAPLPS_MODE_PRODIGY);
    if (!ctx) { printf("create failed\n"); return 1; }

    /* split mid-stream: decoder state must carry across the boundary */
    int32_t half = (int32_t)(n / 2);
    int32_t c1 = naplps_ctx_append(ctx, buf, half);
    naplps_ctx_append(ctx, buf + half, (int32_t)(n - half));
    /* the file is complete, so release a last command whose operands ran to its final byte */
    int32_t c2 = naplps_ctx_flush(ctx);
    printf("append: %d then %d commands\n", c1, c2);
    if (c2 <= 0) { return 1; }

    int steps = 0;
    NaplpsRect dirty;
    for (;;) {
        int32_t r = naplps_ctx_exec_next(ctx, &dirty);
        if (r == NAPLPS_CTX_EXHAUSTED) { break; }
        if (r < 0) { printf("exec error %d\n", r); return 1; }
        steps++;
    }

    int32_t w, h, stride;
    const uint8_t* fb = naplps_ctx_framebuffer(ctx, &w, &h, &stride);
    if (!fb) { printf("framebuffer null\n"); return 1; }
    long lit = 0;
    for (long i = 0; i < (long)w * h; i++) {
        const uint8_t* p = fb + i * 4;
        if (p[0] > 8 || p[1] > 8 || p[2] > 8) { lit++; }
    }

    /* block cursor: one cell filled in green; verify pixels actually change */
    int32_t fr = naplps_ctx_fill_rect(ctx, 5 * 0.0234375, 0.3, 0.0234375, 0.0390625, 6);
    if (fr <= c2) { printf("fill_rect failed: %d\n", fr); return 1; }
    if (naplps_ctx_exec_to(ctx, fr - 1) != fr - 1) { printf("exec_to failed\n"); return 1; }
    fb = naplps_ctx_framebuffer(ctx, &w, &h, &stride);
    long green = 0;
    for (long i = 0; i < (long)w * h; i++) {
        const uint8_t* p = fb + i * 4;
        if (p[0] < 60 && p[1] > 120 && p[2] < 60) { green++; }
    }
    if (green < 200) { printf("fill_rect painted %ld green px (expected a cell block)\n", green); return 1; }

    /* hairline focus border around the filled cell; command_count must track it */
    int32_t sr = naplps_ctx_stroke_rect(ctx, 4 * 0.0234375, 0.25, 3 * 0.0234375, 0.14, 6);
    if (sr <= fr) { printf("stroke_rect failed: %d\n", sr); return 1; }
    if (naplps_ctx_command_count(ctx) != sr) { printf("command_count mismatch after stroke_rect\n"); return 1; }
    if (naplps_ctx_exec_to(ctx, sr - 1) != sr - 1) { printf("exec_to after stroke_rect failed\n"); return 1; }

    const char* s = "FIELD TEXT";
    int32_t after = naplps_ctx_draw_text(ctx, 0.1, 0.1, 7, 3, 0.025, 0.0390625,
                                         (const uint8_t*)s, (int32_t)strlen(s));
    if (after <= fr) { printf("draw_text failed: %d\n", after); return 1; }
    if (naplps_ctx_exec_to(ctx, after - 1) != after - 1) { printf("exec_to failed\n"); return 1; }

    /* text pen: the Prodigy logon ID field (pen 36/256, 74/256; field 6/256 x 10/256)
     * starts at x 90, y 302 (the field's rows 278..301) and is 15 x 24; one character
     * moves the pen one field width */
    const uint8_t m = 'M';
    int32_t tp = naplps_ctx_draw_text(ctx, 36.0 / 256, 74.0 / 256, 7, 0, 6.0 / 256, 10.0 / 256, &m, 1);
    if (tp <= after) { printf("draw_text for pen failed: %d\n", tp); return 1; }
    int32_t px = -1, py = -1, pcw = -1, pch = -1;
    if (naplps_ctx_text_pen(ctx, &px, &py, &pcw, &pch) != 0) { printf("text_pen failed\n"); return 1; }
    if (px != 105 || py != 302 || pcw != 15 || pch != 24) {
        printf("text_pen gave %d,%d %dx%d (expected 105,302 15x24)\n", px, py, pcw, pch);
        return 1;
    }
    if (naplps_ctx_exec_to(ctx, tp - 1) != tp - 1) { printf("exec_to after pen text failed\n"); return 1; }
    if (naplps_ctx_text_pen(ctx, NULL, &py, NULL, NULL) != 0 || py != 302) { printf("text_pen with NULLs failed\n"); return 1; }
    if (naplps_ctx_text_pen((NaplpsCtx)0x7fffffff, &px, &py, &pcw, &pch) != -5) { printf("text_pen bad handle should be -5\n"); return 1; }
    NaplpsCtx fresh = naplps_ctx_create(640, 480, 0);
    if (naplps_ctx_text_pen(fresh, &px, &py, &pcw, &pch) != -3) { printf("text_pen before any byte should be -3\n"); return 1; }
    naplps_ctx_destroy(fresh);
    printf("text pen: 105,302 15x24 after one character\n");

    /* put_pixels: a 4 x 3 magenta block at (-1, -1) is clipped to 3 x 2 at the corner */
    uint8_t block[3 * 4 * 4];
    for (int i = 0; i < 12; i++) {
        block[i * 4 + 0] = 255; block[i * 4 + 1] = 0; block[i * 4 + 2] = 255; block[i * 4 + 3] = 255;
    }
    if (naplps_ctx_put_pixels(ctx, -1, -1, 4, 3, block, 16) != 0) { printf("put_pixels failed\n"); return 1; }
    fb = naplps_ctx_framebuffer(ctx, &w, &h, &stride);
    long magenta = 0;
    for (int32_t y = 0; y < 4; y++) {
        for (int32_t x = 0; x < 5; x++) {
            const uint8_t* p = fb + y * stride + x * 4;
            if (p[0] == 255 && p[1] == 0 && p[2] == 255) { magenta++; }
        }
    }
    if (magenta != 6) { printf("put_pixels stored %ld px at the corner (expected 6)\n", magenta); return 1; }
    if (naplps_ctx_put_pixels(ctx, 0, 0, 4, 3, NULL, 16) != -3) { printf("put_pixels NULL buffer should be -3\n"); return 1; }
    if (naplps_ctx_put_pixels(ctx, 0, 0, 4, 3, block, 15) != -3) { printf("put_pixels short stride should be -3\n"); return 1; }
    if (naplps_ctx_put_pixels(ctx, 0, 0, 0, 3, block, 16) != -3) { printf("put_pixels zero width should be -3\n"); return 1; }
    if (naplps_ctx_put_pixels((NaplpsCtx)0x7fffffff, 0, 0, 4, 3, block, 16) != -5) { printf("put_pixels bad handle should be -5\n"); return 1; }
    NaplpsCtx unset = naplps_ctx_create(640, 480, 0);
    if (naplps_ctx_put_pixels(unset, 0, 0, 4, 3, block, 16) != -3) { printf("put_pixels before any byte should be -3\n"); return 1; }
    naplps_ctx_destroy(unset);
    printf("put pixels: 6 px stored at the corner of a 4 x 3 block\n");

    naplps_ctx_reset(ctx);
    fb = naplps_ctx_framebuffer(ctx, &w, &h, &stride);
    long lit2 = 0;
    for (long i = 0; i < (long)w * h; i++) {
        const uint8_t* p = fb + i * 4;
        if (p[0] | p[1] | p[2]) { lit2++; }
        if (p[3] != 255) { printf("non-opaque alpha after reset\n"); return 1; }
    }

    naplps_ctx_destroy(ctx);
    free(buf);
    printf("stepped %d commands; %ld lit pixels; reset lit %ld\n", steps, lit, lit2);
    int ok = steps > 10 && lit > 1000 && lit2 == 0;
    printf(ok ? "CTX SMOKE PASS\n" : "CTX SMOKE FAIL\n");
    return ok ? 0 : 1;
}

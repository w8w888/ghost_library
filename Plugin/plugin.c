// PLUGIN/2.0 entry points. The menu item opens the library app bundled next to this file.
#include <fcntl.h>
#include <spawn.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/wait.h>

#define EXPORT __attribute__((visibility("default")))
extern char **environ;
static char app_path[4096];

EXPORT int32_t loadu(void *directory, int32_t length) {
    if (!directory || length < 0) return 0;
    int32_t size = length;
    while (size > 0 && (((char *)directory)[size - 1] == '/' || ((char *)directory)[size - 1] == '\0')) size--;
    int written = snprintf(app_path, sizeof app_path, "%.*s/Ghost Library.app", (int)size, (char *)directory);
    free(directory);
    return written > 0 && (size_t)written < sizeof app_path;
}

EXPORT int32_t unload(void) { return 1; }

// `open` hands the app to LaunchServices: a second click brings the window forward,
// and it outlives this host process, whose stdio is Utatane's message channel.
static int open_library(void) {
    posix_spawn_file_actions_t actions;
    if (posix_spawn_file_actions_init(&actions) != 0) return 0;
    posix_spawn_file_actions_addopen(&actions, 0, "/dev/null", O_RDONLY, 0);
    posix_spawn_file_actions_addopen(&actions, 1, "/dev/null", O_WRONLY, 0);
    char *arguments[] = {"/usr/bin/open", app_path, NULL};
    pid_t pid;
    int status = -1;
    int result = posix_spawn(&pid, arguments[0], &actions, NULL, arguments, environ);
    posix_spawn_file_actions_destroy(&actions);
    return result == 0 && waitpid(pid, &status, 0) == pid && WIFEXITED(status) && WEXITSTATUS(status) == 0;
}

static int has_id(const char *message, const char *id) {
    const char *header = strstr(message, "\nID: ");
    size_t count = strlen(id);
    return header && strncmp(header + 5, id, count) == 0 && (header[5 + count] == '\r' || header[5 + count] == '\n');
}

EXPORT void *request(void *input, int32_t *length) {
    if (!input || !length || *length < 0) return NULL;
    char *message = malloc((size_t)*length + 1);
    if (!message) { free(input); return NULL; }
    memcpy(message, input, (size_t)*length);
    message[*length] = '\0';
    free(input);

    const char *reply = "PLUGIN/2.0 204 No Content\r\nCharset: UTF-8\r\n\r\n";
    if (has_id(message, "version")) {
        reply = "PLUGIN/2.0 200 OK\r\nCharset: UTF-8\r\nValue: 1.0.0\r\n\r\n";
    } else if (has_id(message, "OnMenuExec") && !open_library()) {
        reply = "PLUGIN/2.0 500 Internal Server Error\r\nCharset: UTF-8\r\n\r\n";
    }
    free(message);
    *length = (int32_t)strlen(reply);
    return strdup(reply);
}

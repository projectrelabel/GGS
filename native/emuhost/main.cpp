// ggs-emuhost: runs a ROM in the Gearsystem core on behalf of GGS.
// Copyright (C) 2026 GGS contributors
//
// This program is free software: you can redistribute it and/or modify it under
// the terms of the GNU General Public License as published by the Free Software
// Foundation, either version 3 of the License, or (at your option) any later version.
//
// Protocol: one text command per line on stdin, one reply per command on stdout.
// Replies start with "ok", "data <bytes>", "frame <w> <h> <bytes>" or "error <why>".
//   rom <gg|sms> <bytes>   followed by the raw ROM
//   keys <hex mask>        Gearsystem key bits held until changed
//   run <frames>
//   read <hex address> <count>     work RAM only
//   frame                  RGBA picture of the last frame
//   reset | quit

#include <cstdio>
#include <iostream>
#include <memory>
#include <sstream>
#include <string>
#include <vector>
#ifdef _WIN32
#include <fcntl.h>
#include <io.h>
#endif
#include "gearsystem.h"

bool g_mcp_stdio_mode = true; // keeps the core's log out of our replies

namespace {
constexpr size_t kMaxRom = 4 * 1024 * 1024;
constexpr GS_Keys kKeys[] = { Key_Up, Key_Down, Key_Left, Key_Right, Key_1, Key_2, Key_Start };

void Reply(const std::string& text) { std::cout << text << '\n' << std::flush; }

void ReplyBytes(const std::string& head, const u8* data, size_t count)
{
    std::cout << head << ' ' << count << '\n';
    std::cout.write(reinterpret_cast<const char*>(data), static_cast<std::streamsize>(count));
    std::cout << std::flush;
}
}

int main()
{
#ifdef _WIN32
    _setmode(_fileno(stdin), _O_BINARY);
    _setmode(_fileno(stdout), _O_BINARY);
#endif
    std::ios::sync_with_stdio(false);

    auto core = std::make_unique<GearsystemCore>();
    core->Init(GS_PIXEL_RGBA8888);
    std::vector<u8> picture(GS_RESOLUTION_MAX_WIDTH_WITH_OVERSCAN * GS_RESOLUTION_MAX_HEIGHT_WITH_OVERSCAN * 4);
    std::vector<s16> samples(GS_AUDIO_BUFFER_SIZE);
    bool loaded = false;
    unsigned held = 0;

    std::string line;
    while (std::getline(std::cin, line))
    {
        std::istringstream in(line);
        std::string command;
        in >> command;

        if (command == "quit")
        {
            Reply("ok");
            return 0;
        }
        if (command == "hello")
        {
            Reply("ok ggs-emuhost 1");
            continue;
        }
        if (command == "rom")
        {
            std::string kind;
            size_t size = 0;
            in >> kind >> size;
            if (!in || size == 0 || size > kMaxRom || (kind != "gg" && kind != "sms"))
            {
                Reply("error bad rom command");
                return 1; // the byte stream can no longer be trusted
            }
            std::vector<u8> rom(size);
            if (!std::cin.read(reinterpret_cast<char*>(rom.data()), static_cast<std::streamsize>(size)))
                return 1;
            loaded = core->LoadROMFromBuffer(rom.data(), static_cast<int>(size), nullptr, ("game." + kind).c_str());
            Reply(loaded ? "ok" : "error the emulator rejected this ROM");
            continue;
        }
        if (!loaded)
        {
            Reply("error no ROM loaded");
            continue;
        }
        if (command == "keys")
        {
            unsigned mask = 0;
            in >> std::hex >> mask;
            if (!in) { Reply("error bad keys command"); continue; }
            for (GS_Keys key : kKeys)
            {
                if ((mask & key) && !(held & key)) core->KeyPressed(Joypad_1, key);
                if (!(mask & key) && (held & key)) core->KeyReleased(Joypad_1, key);
            }
            held = mask;
            Reply("ok");
        }
        else if (command == "run")
        {
            int frames = 0;
            in >> frames;
            if (!in || frames < 1 || frames > 100000) { Reply("error bad run command"); continue; }
            for (int i = 0; i < frames; i++)
            {
                int count = 0;
                core->RunToVBlank(picture.data(), samples.data(), &count);
            }
            Reply("ok");
        }
        else if (command == "read")
        {
            unsigned address = 0, count = 0;
            in >> std::hex >> address >> std::dec >> count;
            if (!in || address < 0xC000 || count == 0 || count > 0x2000 || address + count > 0xE000)
            {
                Reply("error only work RAM (C000-DFFF) can be read");
                continue;
            }
            ReplyBytes("data", core->GetMemory()->GetMemoryMap() + address, count);
        }
        else if (command == "frame")
        {
            GS_RuntimeInfo info;
            core->GetRuntimeInfo(info);
            ReplyBytes("frame " + std::to_string(info.screen_width) + ' ' + std::to_string(info.screen_height),
                       picture.data(), static_cast<size_t>(info.screen_width) * info.screen_height * 4);
        }
        else if (command == "reset")
        {
            core->ResetROM();
            Reply("ok");
        }
        else
            Reply("error unknown command");
    }
    return 0;
}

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
//   run <frames>           replies "ok break <hex address>" if it stopped at a breakpoint. An address from 8000 on has its bank in front, as in 58123
//   break <hex address>... where to stop, before the instruction there; none removes them all
//   sound                  the samples since the last time, 16-bit stereo at 44100 Hz; at most the last second
//   write <hex address> <hex value>     one byte of work RAM
//   saved                  the cartridge's save memory
//   restore <bytes>        followed by save memory to put back
//   read <hex address> <count>     work RAM only
//   frame                  RGBA picture of the last frame
//   moment                 everything the console holds now
//   return <bytes>         followed by a moment of the same ROM to go back to; held keys stay held
//   reset | quit

#include <algorithm>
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
constexpr size_t kSaveSize = 8 * 1024, kSecond = 44100 * 2;
constexpr size_t kMaxRom = 4 * 1024 * 1024, kMaxMoment = 1024 * 1024;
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
    std::vector<s16> samples(GS_AUDIO_BUFFER_SIZE), heard;
    bool stops = false;
    std::vector<unsigned> wanted;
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
            Reply("ok ggs-emuhost 4");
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
            GearsystemCore::GS_Debug_Run debug = {};
            debug.stop_on_breakpoint = true;
            bool stopped = false;
            unsigned at = 0;
            for (int i = 0; i < frames && !stopped; i++)
            {
                int count = 0;
                stopped = core->RunToVBlank(picture.data(), samples.data(), &count, stops ? &debug : nullptr) && stops;
                if (stopped)
                {
                    // Every bank is read through the same addresses, so the same place in another bank is not it.
                    at = core->GetProcessor()->GetState()->PC->GetValue();
                    if (at >= 0x8000 && at < 0xC000) at |= static_cast<unsigned>(core->GetMemory()->GetMemoryMap()[0xFFFF]) << 16;
                    if (std::find(wanted.begin(), wanted.end(), at) == wanted.end())
                    {
                        stopped = false;
                        i--; // the rest of this frame is still to come
                    }
                }
                heard.insert(heard.end(), samples.begin(), samples.begin() + count);
                if (heard.size() > kSecond) heard.erase(heard.begin(), heard.end() - kSecond);
            }
            if (stopped)
            {
                char where[32];
                snprintf(where, sizeof where, "ok break %x", at);
                Reply(where);
            }
            else Reply("ok");
        }
        else if (command == "break")
        {
            core->GetProcessor()->ResetBreakpoints();
            stops = false;
            wanted.clear();
            for (unsigned address; in >> std::hex >> address; wanted.push_back(address))
                stops = core->GetProcessor()->AddBreakpoint(static_cast<u16>(address)) || stops;
            Reply("ok");
        }
        else if (command == "sound")
        {
            ReplyBytes("data", reinterpret_cast<const u8*>(heard.data()), heard.size() * sizeof(s16));
            heard.clear();
        }
        else if (command == "write")
        {
            unsigned address = 0, value = 0;
            in >> std::hex >> address >> value;
            if (!in || address < 0xC000 || address >= 0xE000 || value > 255) { Reply("error bad write command"); continue; }
            core->GetMemory()->GetMemoryMap()[address] = static_cast<u8>(value);
            core->GetMemory()->GetMemoryMap()[address + 0x2000] = static_cast<u8>(value);
            Reply("ok");
        }
        else if (command == "saved")
        {
            MemoryRule* rule = core->GetMemory()->GetCurrentRule();
            ReplyBytes("data", rule->GetCartRam(), std::min<size_t>(rule->GetCartRamSize(), kSaveSize));
        }
        else if (command == "restore")
        {
            size_t size = 0;
            in >> size;
            if (!in || size > kSaveSize) { Reply("error bad restore command"); return 1; }
            std::vector<char> saved(size);
            if (!std::cin.read(saved.data(), static_cast<std::streamsize>(size))) return 1;
            MemoryRule* rule = core->GetMemory()->GetCurrentRule();
            std::copy_n(saved.begin(), std::min(size, rule->GetCartRamSize()), rule->GetCartRam());
            Reply("ok");
        }
        else if (command == "moment")
        {
            size_t size = 0;
            if (!core->SaveState(nullptr, size) || size == 0) { Reply("error the moment could not be kept"); continue; }
            std::vector<u8> moment(size);
            if (!core->SaveState(moment.data(), size)) { Reply("error the moment could not be kept"); continue; }
            ReplyBytes("data", moment.data(), size);
        }
        else if (command == "return")
        {
            size_t size = 0;
            in >> size;
            if (!in || size == 0 || size > kMaxMoment) { Reply("error bad return command"); return 1; }
            std::vector<u8> moment(size);
            if (!std::cin.read(reinterpret_cast<char*>(moment.data()), static_cast<std::streamsize>(size))) return 1;
            if (!core->LoadState(moment.data(), size)) { Reply("error the moment could not be returned to"); continue; }
            // The buttons that were down then may not be now.
            for (GS_Keys key : kKeys)
                if (held & key) core->KeyPressed(Joypad_1, key); else core->KeyReleased(Joypad_1, key);
            heard.clear();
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

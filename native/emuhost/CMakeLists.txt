cmake_minimum_required(VERSION 3.20)
project(ggs-emuhost C CXX)
include(FetchContent)

if(NOT CMAKE_BUILD_TYPE AND NOT CMAKE_CONFIGURATION_TYPES)
  set(CMAKE_BUILD_TYPE Release)
endif()
set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)

# Pinned by commit, so the content is fixed. SOURCE_SUBDIR points nowhere on
# purpose: Gearsystem's own build files are not used.
FetchContent_Declare(gearsystem
  GIT_REPOSITORY https://github.com/drhelius/Gearsystem.git
  GIT_TAG 5df4bb34d4ff665960cc7a824ec2de55c13089ee
  PATCH_COMMAND ${CMAKE_COMMAND} -DCORE=<SOURCE_DIR> -DSTUB=${CMAKE_CURRENT_SOURCE_DIR}/no-fm
                -P ${CMAKE_CURRENT_SOURCE_DIR}/replace-fm.cmake
  UPDATE_DISCONNECTED TRUE
  SOURCE_SUBDIR not-used)
FetchContent_MakeAvailable(gearsystem)

file(GLOB CORE_SOURCES CONFIGURE_DEPENDS
  ${gearsystem_SOURCE_DIR}/src/*.cpp
  ${gearsystem_SOURCE_DIR}/src/audio/*.cpp)

add_executable(ggs-emuhost main.cpp ${CORE_SOURCES}
  ${gearsystem_SOURCE_DIR}/src/audio/emu2413/emu2413.c
  ${gearsystem_SOURCE_DIR}/platforms/shared/dependencies/miniz/miniz.c)
target_include_directories(ggs-emuhost PRIVATE
  ${gearsystem_SOURCE_DIR}/src
  ${gearsystem_SOURCE_DIR}/platforms/shared/dependencies/miniz)
target_compile_definitions(ggs-emuhost PRIVATE EMULATOR_BUILD="5df4bb3-ggs" GS_DISABLE_VGMRECORDER)
if(MSVC)
  target_compile_definitions(ggs-emuhost PRIVATE _CRT_SECURE_NO_WARNINGS NOMINMAX)
  set_property(TARGET ggs-emuhost PROPERTY MSVC_RUNTIME_LIBRARY "MultiThreaded")
endif()
# Same folder for single- and multi-config generators.
set_target_properties(ggs-emuhost PROPERTIES RUNTIME_OUTPUT_DIRECTORY "$<1:${CMAKE_BINARY_DIR}/bin>")

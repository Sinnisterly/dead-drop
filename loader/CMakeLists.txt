cmake_minimum_required(VERSION 3.24)
project(DeadDropLoader C RC)

set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

add_library(version SHARED dllmain.c mono_host.c payload.rc)
set_target_properties(version PROPERTIES OUTPUT_NAME "version" PREFIX "")
set_source_files_properties(payload.rc PROPERTIES OBJECT_DEPENDS "${CMAKE_CURRENT_SOURCE_DIR}/payload.bin")

target_compile_definitions(version PRIVATE WIN32_LEAN_AND_MEAN _CRT_SECURE_NO_WARNINGS)
target_compile_options(version PRIVATE /W4 /Zi)
# PDB always, and record only its file name in the DLL.
target_link_options(version PRIVATE
    "/DEF:${CMAKE_CURRENT_SOURCE_DIR}/version.def"
    /DEBUG /OPT:REF /OPT:ICF /PDBALTPATH:version.pdb)

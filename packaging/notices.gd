extends SceneTree
# Writes the licence of Godot and those of everything inside it. Used by package-windows.sh:
#   godot --headless --path game --script ../packaging/notices.gd -- /file/to/write

func _init():
	var out := FileAccess.open(OS.get_cmdline_user_args()[0], FileAccess.WRITE)
	out.store_string("Godot Engine\n============\n\n" + Engine.get_license_text() + "\n\n")
	out.store_string("Parts of Godot by others\n========================\n\n")
	for component in Engine.get_copyright_info():
		out.store_string(component["name"] + "\n")
		for part in component["parts"]:
			for holder in part["copyright"]:
				out.store_string("  Copyright " + holder + "\n")
			out.store_string("  Licence: " + part["license"] + "\n")
		out.store_string("\n")
	var licences := Engine.get_license_info()
	for name in licences:
		out.store_string("Licence " + name + "\n" + "-".repeat(8 + name.length()) + "\n\n" + licences[name] + "\n\n")
	out.close()
	quit()

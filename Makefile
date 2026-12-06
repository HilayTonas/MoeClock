UUID := moeclock@zerftein.github.io
SCHEMA := schemas/org.gnome.shell.extensions.moeclock.gschema.xml
ZIP := $(UUID).shell-extension.zip

.PHONY: assets schema pack install

assets:
	python3 tools/build_assets.py

schema:
	glib-compile-schemas schemas

pack: schema
	gnome-extensions pack --force \
		--schema=$(SCHEMA) \
		--extra-source=assets \
		--out-dir=. .

install: pack
	gnome-extensions install --force $(ZIP)

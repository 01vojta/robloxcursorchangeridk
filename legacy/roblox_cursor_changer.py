import sys
import subprocess

# Auto-install missing requirements before loading other libraries
def install_requirements():
    required_packages = {
        "customtkinter": "customtkinter",
        "PIL": "Pillow"
    }
    missing_packages = []
    for import_name, package_name in required_packages.items():
        try:
            __import__(import_name)
        except ImportError:
            missing_packages.append(package_name)

    if missing_packages:
        print(f"Missing packages: {missing_packages}. Installing them now...")
        try:
            subprocess.check_call([sys.executable, "-m", "pip", "install"] + missing_packages)
            print("Successfully installed missing packages.")
        except Exception as e:
            print(f"Error installing packages: {e}")
            try:
                import tkinter as tk
                from tkinter import messagebox
                root = tk.Tk()
                root.withdraw()
                messagebox.showerror(
                    "Dependency Error",
                    f"This application requires the following packages: {missing_packages}.\n\n"
                    f"An error occurred while trying to install them automatically:\n{e}\n\n"
                    "Please run: pip install " + " ".join(missing_packages)
                )
            except Exception:
                pass
            sys.exit(1)

# Run the installation check before standard imports
install_requirements()

import os
import json
import re
import urllib.request
import urllib.error
import xml.etree.ElementTree as ET
from io import BytesIO
import tkinter as tk
from tkinter import filedialog, messagebox
import customtkinter as ctk
from PIL import Image

# Set appearance mode and color theme
ctk.set_appearance_mode("System")
ctk.set_default_color_theme("blue")

class RobloxCursorChanger(ctk.CTk):
    def __init__(self):
        super().__init__()

        self.title("Roblox Cursor Changer")
        self.geometry("850x1050")
        self.resizable(False, False)

        # File paths for cursors
        self.cursor_paths = {
            "ArrowCursor": "",
            "ArrowFarCursor": "",
            "IBeamCursor": "",
            "MouseLockedCursor": ""
        }
        
        # State for Dynamic Previews
        self.preview_labels = {}
        self.preview_images = {}
        self.ctk_images = {}
        
        self.preset_file = "config.json"
        
        # Dedicated downloads directory for imported assets
        self.downloads_dir = os.path.join(os.path.dirname(os.path.abspath(__file__)), "downloads")
        os.makedirs(self.downloads_dir, exist_ok=True)

        self.log_box = None 

        self.setup_ui()
        self.log_message("Application started. Ready to change cursors.")

    def setup_ui(self):
        # Initialize log box safely
        self.log_box = ctk.CTkTextbox(self, height=100, state="disabled")

        # 1. Title Label
        title_label = ctk.CTkLabel(self, text="Roblox Cursor Changer", font=ctk.CTkFont(size=24, weight="bold"))
        title_label.pack(pady=(20, 10))

        # 2. Resolution Frame
        res_frame = ctk.CTkFrame(self)
        res_frame.pack(pady=10, padx=20, fill="x")
        
        res_label = ctk.CTkLabel(res_frame, text="Resolution Options:", font=ctk.CTkFont(weight="bold"))
        res_label.pack(side="left", padx=10, pady=10)

        self.resolution_var = ctk.StringVar(value="64")
        
        res_64 = ctk.CTkRadioButton(res_frame, text="64 x 64 (Recommended)", variable=self.resolution_var, value="64", command=self.update_previews)
        res_64.pack(side="left", padx=10)
        
        res_128 = ctk.CTkRadioButton(res_frame, text="128 x 128", variable=self.resolution_var, value="128", command=self.update_previews)
        res_128.pack(side="left", padx=10)
        
        res_original = ctk.CTkRadioButton(res_frame, text="Keep Original", variable=self.resolution_var, value="original", command=self.update_previews)
        res_original.pack(side="left", padx=10)

        # 3. Graphic Scale Slider Frame
        self.scale_frame = ctk.CTkFrame(self)
        self.scale_frame.pack(pady=(0, 10), padx=20, fill="x")

        self.scale_label = ctk.CTkLabel(self.scale_frame, text="Graphic Scale: 100%", font=ctk.CTkFont(weight="bold"))
        self.scale_label.pack(side="left", padx=10, pady=10)

        self.scale_slider = ctk.CTkSlider(
            self.scale_frame, 
            from_=10, to=100, number_of_steps=18, 
            command=self.on_scale_change
        )
        self.scale_slider.set(100)
        self.scale_slider.pack(side="left", padx=10, fill="x", expand=True)

        # 4. Cursor Slots Frame
        self.slots_frame = ctk.CTkFrame(self)
        self.slots_frame.pack(pady=10, padx=20, fill="both") 
        
        self.path_labels = {}

        self.create_cursor_slot(self.slots_frame, "Arrow Cursor", "ArrowCursor")
        self.create_cursor_slot(self.slots_frame, "Arrow Far Cursor", "ArrowFarCursor")
        self.create_cursor_slot(self.slots_frame, "I-Beam Cursor", "IBeamCursor")
        self.create_cursor_slot(self.slots_frame, "Shiftlock Cursor", "MouseLockedCursor")

        # 5. Actions Frame
        actions_frame = ctk.CTkFrame(self, fg_color="transparent")
        actions_frame.pack(pady=10, padx=20, fill="x")

        apply_all_btn = ctk.CTkButton(actions_frame, text="Apply File to All", command=self.apply_to_all)
        apply_all_btn.pack(side="left", padx=5, expand=True, fill="x")

        apply_id_all_btn = ctk.CTkButton(actions_frame, text="Apply ID to All", command=self.apply_id_to_all)
        apply_id_all_btn.pack(side="left", padx=5, expand=True, fill="x")

        save_preset_btn = ctk.CTkButton(actions_frame, text="Save Preset", command=self.save_preset)
        save_preset_btn.pack(side="left", padx=5, expand=True, fill="x")

        load_preset_btn = ctk.CTkButton(actions_frame, text="Load Preset", command=self.load_preset)
        load_preset_btn.pack(side="left", padx=5, expand=True, fill="x")

        # 6. APPLY CURSORS Button
        apply_btn = ctk.CTkButton(self, text="APPLY CURSORS", font=ctk.CTkFont(size=18, weight="bold"), height=50, fg_color="#2FA572", hover_color="#1F7A52", command=self.apply_cursors)
        apply_btn.pack(pady=(10, 20), padx=20, fill="x")

        # 7. Status Log Label
        log_label = ctk.CTkLabel(self, text="Status Log:", font=ctk.CTkFont(weight="bold"))
        log_label.pack(anchor="w", padx=20)
        
        # 8. Log Box
        self.log_box.pack(pady=(0, 20), padx=20, fill="x")

    def create_cursor_slot(self, parent, display_name, internal_name):
        slot = ctk.CTkFrame(parent)
        slot.pack(pady=10, padx=10, fill="x")

        preview_container = ctk.CTkFrame(slot, width=128, height=128, fg_color="transparent")
        preview_container.pack(side="left", padx=10, pady=10)
        preview_container.pack_propagate(False)
        
        preview_label = ctk.CTkLabel(preview_container, text="No Preview")
        preview_label.pack(expand=True)
        self.preview_labels[internal_name] = preview_label

        label = ctk.CTkLabel(slot, text=display_name, width=130, anchor="w", font=ctk.CTkFont(weight="bold"))
        label.pack(side="left", padx=10)

        browse_btn = ctk.CTkButton(slot, text="Browse...", width=80, command=lambda n=internal_name: self.browse_image(n))
        browse_btn.pack(side="left", padx=5)

        load_id_btn = ctk.CTkButton(slot, text="Load ID...", width=80, command=lambda n=internal_name: self.load_from_id(n))
        load_id_btn.pack(side="left", padx=5)

        path_label = ctk.CTkLabel(slot, text="No image selected", anchor="w")
        path_label.pack(side="left", padx=10, fill="x", expand=True)
        
        self.path_labels[internal_name] = path_label

    def on_scale_change(self, value):
        self.scale_label.configure(text=f"Graphic Scale: {int(value)}%")
        self.update_previews()

    def update_previews(self):
        res_setting = self.resolution_var.get()
        scale_val = int(self.scale_slider.get()) / 100.0

        if res_setting == "original":
            self.scale_slider.configure(state="disabled")
            self.scale_label.configure(text_color="gray")
        else:
            self.scale_slider.configure(state="normal")
            self.scale_label.configure(text_color=("black", "white"))

        preview_size = (64, 64) if res_setting == "64" else (128, 128)

        for name, path in self.cursor_paths.items():
            if path and os.path.exists(path):
                try:
                    if name not in self.preview_images:
                        self.preview_images[name] = Image.open(path).convert("RGBA")
                    
                    pil_img = self.preview_images[name].copy()
                    
                    if res_setting != "original" and scale_val < 1.0:
                        inner_w = int(preview_size[0] * scale_val)
                        inner_h = int(preview_size[1] * scale_val)
                        
                        if inner_w < 1: inner_w = 1
                        if inner_h < 1: inner_h = 1

                        try:
                            resample_filter = Image.Resampling.LANCZOS
                        except AttributeError:
                            resample_filter = Image.ANTIALIAS
                            
                        inner_img = pil_img.resize((inner_w, inner_h), resample_filter)
                        
                        canvas = Image.new("RGBA", preview_size, (255, 255, 255, 0))
                        
                        offset_x = (preview_size[0] - inner_w) // 2
                        offset_y = (preview_size[1] - inner_h) // 2
                        canvas.paste(inner_img, (offset_x, offset_y), inner_img)
                        
                        pil_img = canvas

                    ctk_img = ctk.CTkImage(light_image=pil_img, dark_image=pil_img, size=preview_size)
                    
                    self.ctk_images[name] = ctk_img
                    self.preview_labels[name].configure(image=ctk_img, text="")
                except Exception as e:
                    self.log_message(f"Error loading preview for {name}: {e}")
            else:
                blank_img = ctk.CTkImage(Image.new("RGBA", preview_size, (255, 255, 255, 0)), size=preview_size)
                self.ctk_images[name] = blank_img
                self.preview_labels[name].configure(image=blank_img, text="No Preview")

    def _fetch_roblox_asset_data(self, asset_id):
        endpoints = [
            f"https://assetdelivery.roblox.com/v2/assetId/{asset_id}",
            f"https://assetdelivery.roblox.com/v1/asset/?id={asset_id}",
            f"http://www.roblox.com/asset/?id={asset_id}"
        ]

        headers = {'User-Agent': 'Mozilla/5.0 (Windows NT 10.0; Win64; x64)'}

        for url in endpoints:
            try:
                req = urllib.request.Request(url, headers=headers)
                with urllib.request.urlopen(req) as response:
                    data = response.read()

                if data.strip().startswith(b'{'):
                    try:
                        json_data = json.loads(data.decode('utf-8', errors='ignore'))
                        location_url = json_data.get("locations", [{}])[0].get("location")
                        if location_url:
                            cdn_req = urllib.request.Request(location_url, headers=headers)
                            with urllib.request.urlopen(cdn_req) as cdn_resp:
                                return cdn_resp.read()
                    except Exception:
                        pass 

                return data
            except Exception as e:
                self.log_message(f"Endpoint fallback ({url}) failed: {e}")
                continue

        raise ValueError(f"All standard Roblox endpoints failed to fetch data for Asset {asset_id}.")

    def load_from_id(self, internal_name):
        dialog = ctk.CTkInputDialog(text="Enter Roblox Asset ID or URL:", title="Load from ID")
        user_input = dialog.get_input()
        if not user_input:
            return
            
        match = re.search(r'\d+', user_input)
        if not match:
            messagebox.showerror("Error", "No valid numeric ID found in input.")
            return
            
        asset_id = match.group(0)
        self.log_message(f"Fetching Asset ID {asset_id} for {internal_name}...")
        self.download_roblox_asset(asset_id, internal_name=internal_name)

    def apply_id_to_all(self):
        dialog = ctk.CTkInputDialog(text="Enter Roblox Asset ID or URL to apply to ALL slots:", title="Apply ID to All")
        user_input = dialog.get_input()
        if not user_input:
            return
            
        match = re.search(r'\d+', user_input)
        if not match:
            messagebox.showerror("Error", "No valid numeric ID found in input.")
            return
            
        asset_id = match.group(0)
        self.log_message(f"Fetching Asset ID {asset_id} to apply to ALL cursors...")
        self.download_roblox_asset(asset_id, apply_to_all=True)

    def download_roblox_asset(self, asset_id, internal_name=None, apply_to_all=False):
        try:
            # 1. Fetch raw payload via robust fallback endpoints
            data = self._fetch_roblox_asset_data(asset_id)

            # 2. Bypass parsing entirely if the fetched data is ALREADY a valid raw Image
            if not data.startswith(b'\x89PNG') and not data.startswith(b'\xff\xd8'):
                self.log_message("Data is a Decal/Model. Parsing payload to extract true Image ID...")
                true_image_id = None
                data_str = data.decode('utf-8', errors='ignore')
                
                # Look for rbxassetid://..., id=..., or assetId=...
                found_ids = re.findall(r'(?:id|assetId|rbxassetid)[:= /]*(\d+)', data_str, re.IGNORECASE)
                if found_ids:
                    # Ensure we don't accidentally pick the original parent asset_id if it's mirrored in the text
                    for fid in found_ids:
                        if fid != str(asset_id):
                            true_image_id = fid
                            break
                    if not true_image_id:
                        true_image_id = found_ids[0]

                if not true_image_id:
                    raise ValueError("Could not extract an underlying Image ID. Are you sure this is a Decal or Image?")

                self.log_message(f"Resolved Decal {asset_id} to Image ID {true_image_id}. Fetching image...")
                data = self._fetch_roblox_asset_data(true_image_id)

            # 3. Final validation to ensure byte stream is actually an Image
            try:
                img = Image.open(BytesIO(data))
                img.verify()
            except Exception as e:
                raise ValueError(f"The downloaded data stream is not a valid image file. {e}")

            # 4. Save to local downloads directory
            save_path = os.path.join(self.downloads_dir, f"asset_{asset_id}.png")
            
            img = Image.open(BytesIO(data)).convert("RGBA")
            img.save(save_path, "PNG")

            # 5. Route the file path to either ONE slot or ALL slots
            if apply_to_all:
                for name in self.cursor_paths:
                    self.cursor_paths[name] = save_path
                    self.update_path_label(name, save_path)
                    
                    if name in self.preview_images:
                        del self.preview_images[name]
                self.log_message(f"Successfully applied Asset ID {asset_id} to ALL cursor slots.")
            else:
                self.cursor_paths[internal_name] = save_path
                self.update_path_label(internal_name, save_path)
                
                if internal_name in self.preview_images:
                    del self.preview_images[internal_name]
                self.log_message(f"Successfully loaded Asset ID {asset_id} for {internal_name}.")
                
            self.update_previews()

        except Exception as e:
            self.log_message(f"Validation/Download failed for Asset {asset_id}: {e}")
            messagebox.showerror("Error", f"Failed to fetch or parse Asset ID.\n\nDetails: {e}")

    def browse_image(self, internal_name):
        file_path = filedialog.askopenfilename(
            title=f"Select Custom {internal_name} Image",
            filetypes=[("Image Files", "*.png *.jpg *.jpeg")]
        )
        if file_path:
            self.cursor_paths[internal_name] = file_path
            self.update_path_label(internal_name, file_path)
            
            if internal_name in self.preview_images:
                del self.preview_images[internal_name]
                
            self.update_previews()
            self.log_message(f"Selected {os.path.basename(file_path)} for {internal_name}")

    def apply_to_all(self):
        file_path = filedialog.askopenfilename(
            title="Select Image to Apply to All Cursors",
            filetypes=[("Image Files", "*.png *.jpg *.jpeg")]
        )
        if file_path:
            for name in self.cursor_paths:
                self.cursor_paths[name] = file_path
                self.update_path_label(name, file_path)
                
                if name in self.preview_images:
                    del self.preview_images[name]
                    
            self.update_previews()
            self.log_message(f"Applied {os.path.basename(file_path)} to all cursors.")

    def update_path_label(self, internal_name, path):
        if path:
            display_path = (path[:40] + '...') if len(path) > 40 else path
            self.path_labels[internal_name].configure(text=display_path)
        else:
            self.path_labels[internal_name].configure(text="No image selected")

    def log_message(self, message):
        if hasattr(self, 'log_box') and self.log_box is not None:
            self.log_box.configure(state="normal")
            self.log_box.insert("end", message + "\n")
            self.log_box.see("end")
            self.log_box.configure(state="disabled")
        print(message)

    def save_preset(self):
        try:
            with open(self.preset_file, 'w') as f:
                json.dump(self.cursor_paths, f, indent=4)
            self.log_message(f"Preset saved to {self.preset_file}.")
            messagebox.showinfo("Success", "Preset saved successfully!")
        except Exception as e:
            self.log_message(f"Error saving preset: {e}")
            messagebox.showerror("Error", f"Failed to save preset:\n{e}")

    def load_preset(self):
        if not os.path.exists(self.preset_file):
            messagebox.showwarning("Warning", "No preset file found.")
            return

        try:
            with open(self.preset_file, 'r') as f:
                data = json.load(f)
                for name, path in data.items():
                    if name in self.cursor_paths:
                        self.cursor_paths[name] = path
                        self.update_path_label(name, path)
                        
                        if name in self.preview_images:
                            del self.preview_images[name]
                            
            self.update_previews()
            self.log_message("Preset loaded.")
        except Exception as e:
            self.log_message(f"Error loading preset: {e}")
            messagebox.showerror("Error", f"Failed to load preset:\n{e}")

    def get_latest_roblox_version_path(self):
        home_dir = os.path.expanduser("~")
        voidstrap_base = os.path.join(home_dir, "AppData", "Local", "Voidstrap", "RblxVersions")
        standard_base = os.path.join(home_dir, "AppData", "Local", "Roblox", "Versions")

        base_path = None
        if os.path.exists(voidstrap_base):
            base_path = voidstrap_base
            self.log_message(f"Detected Voidstrap directory.")
        elif os.path.exists(standard_base):
            base_path = standard_base
            self.log_message(f"Detected standard Roblox directory.")
        else:
            self.log_message("Error: Could not find Voidstrap or standard Roblox installations.")
            return None

        try:
            subdirs = [os.path.join(base_path, d) for d in os.listdir(base_path) if os.path.isdir(os.path.join(base_path, d)) and d.startswith("version-")]
            if not subdirs:
                self.log_message("Error: No version folders found in directory.")
                return None
                
            latest_version = max(subdirs, key=os.path.getmtime)
            self.log_message(f"Found latest version: {os.path.basename(latest_version)}")
            return latest_version
            
        except Exception as e:
            self.log_message(f"Error scanning version folders: {e}")
            return None

    def process_image(self, source_path, target_path):
        try:
            with Image.open(source_path) as img:
                img = img.convert("RGBA")
                
                res_setting = self.resolution_var.get()
                scale_val = int(self.scale_slider.get()) / 100.0

                if res_setting != "original":
                    size = int(res_setting)
                    try:
                        resample_filter = Image.Resampling.LANCZOS
                    except AttributeError:
                        resample_filter = Image.ANTIALIAS

                    if scale_val < 1.0:
                        inner_size = int(size * scale_val)
                        if inner_size < 1: inner_size = 1
                        
                        inner_img = img.resize((inner_size, inner_size), resample_filter)
                        
                        canvas = Image.new("RGBA", (size, size), (255, 255, 255, 0))
                        offset = (size - inner_size) // 2
                        
                        canvas.paste(inner_img, (offset, offset), inner_img)
                        img = canvas
                    else:
                        img = img.resize((size, size), resample_filter)
                
                img.save(target_path, "PNG")
                return True
        except Exception as e:
            self.log_message(f"Error processing image {source_path}: {e}")
            return False

    def apply_cursors(self):
        has_selection = any(path != "" for path in self.cursor_paths.values())
        if not has_selection:
            messagebox.showwarning("Warning", "No images selected to apply.")
            return

        latest_version_path = self.get_latest_roblox_version_path()
        if not latest_version_path:
            messagebox.showerror("Error", "Could not locate Roblox version directory.\nCheck the status log for details.")
            return

        keyboard_mouse_dir = os.path.join(latest_version_path, "content", "textures", "Cursors", "KeyboardMouse")
        textures_dir = os.path.join(latest_version_path, "content", "textures")

        os.makedirs(keyboard_mouse_dir, exist_ok=True)
        os.makedirs(textures_dir, exist_ok=True)

        success_count = 0
        total_attempted = 0

        for cursor_name, source_path in self.cursor_paths.items():
            if not source_path:
                continue
            
            if not os.path.exists(source_path):
                self.log_message(f"Error: Selected file does not exist: {source_path}")
                continue

            total_attempted += 1

            if cursor_name == "MouseLockedCursor":
                target_dir = textures_dir
            else:
                target_dir = keyboard_mouse_dir
                
            target_file_path = os.path.join(target_dir, f"{cursor_name}.png")

            self.log_message(f"Processing {cursor_name}...")
            
            if self.process_image(source_path, target_file_path):
                self.log_message(f"Successfully applied {cursor_name}.png")
                success_count += 1
            else:
                self.log_message(f"Failed to apply {cursor_name}.png")

        if success_count > 0:
            msg = f"Successfully applied {success_count} cursor(s)!"
            self.log_message(msg)
            messagebox.showinfo("Success", msg)
        elif total_attempted > 0:
            messagebox.showerror("Error", "Failed to apply cursors. Check the status log.")

if __name__ == "__main__":
    app = RobloxCursorChanger()
    app.mainloop()
